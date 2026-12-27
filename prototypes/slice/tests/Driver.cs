using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Plays the slice through its <see cref="Controls"/>, one physics tick per step, the way a
/// player's hands would: look, walk, press and hold. Shared by the playthrough test and the
/// screenshots. Each routine is an iterator that yields once per tick.
/// </summary>
public sealed class Driver
{
    public readonly Game.Game Game;
    public Controls Controls => Game.Controls;

    public Driver(Game.Game game) => Game = game;

    /// <summary>The one pilot for this game's controls: it mirrors the cockpit's stick, so two would each mirror it wrong.</summary>
    public Pilot Pilot => _pilot ??= new Pilot(Game, this);
    Pilot _pilot;

    /// <summary>The shared harness for this game: the start the world choice names, travel, the world probe.</summary>
    public Harness Harness => _harness ??= new Harness(this);
    Harness _harness;

    const float Sensitivity = 0.0025f;

    /// <summary>Every zone in play, each in its own Godot world under the game (T2.2).</summary>
    public IEnumerable<Slice.Surface.SurfaceZone> Zones => Game.GetChildren().OfType<OwnWorld>().SelectMany(w => w.GetChildren().OfType<Slice.Surface.SurfaceZone>());

    /// <summary>Whether a zone's world is parked (<see cref="OwnWorld.Park"/>).</summary>
    public static bool Parked(Slice.Surface.SurfaceZone z) => OwnWorld.Of(z).Parked;

    /// <summary>
    /// Who has the sun's shadow map (T2.7): the sky lights casting in the picture drawn (shown, dark or lit: a dark light's shadows
    /// still take their share), those set to cast outside it (a world not drawn, shown or not: drawn again it would bring them), and
    /// the stars in the picture with more than one casting.
    /// </summary>
    public static (int Drawn, int Outside, int Doubled) Casting(Node any)
    {
        int drawn = 0, outside = 0;
        var stars = new Dictionary<object, int>();
        foreach (DirectionalLight3D l in any.GetTree().Root.FindChildren("*", nameof(DirectionalLight3D), true, false).Cast<DirectionalLight3D>())
        {
            if (!l.ShadowEnabled || l.SkyMode == DirectionalLight3D.SkyModeEnum.SkyOnly) continue;
            if (GalHack.View.Viewer.Of(l) == null) { outside++; continue; }
            if (!l.IsVisibleInTree()) continue;
            drawn++;
            object star = PlanetSurface.Skies.SunShadows.StarOf(l);
            stars[star] = stars.GetValueOrDefault(star) + 1;
        }
        return (drawn, outside, stars.Values.Count(n => n > 1));
    }

    /// <summary>Whether a node is in the picture drawn now: its world is the drawn one (the view's World3D).</summary>
    public static bool InDrawnWorld(Node n) => n.GetViewport().FindWorld3D() == n.GetTree().Root.World3D;

    /// <summary>Waits for the planet, the pod's landing and the ground under the survivor; then on to the start the world choice names (<see cref="Harness.Start"/>).</summary>
    public IEnumerable<int> UntilPlaying(double timeout = 120)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!Game.Playing)
        {
            if (watch.Elapsed.TotalSeconds > timeout) throw new TimeoutException($"still {Game.Phase} after {timeout} s ({Game.Making})");
            yield return 0;
        }
        while (!Game.Zone.Streamer.ReadyAround(Game.Survivor.WorldFeet, 1, needCollision: true))
        {
            if (watch.Elapsed.TotalSeconds > timeout) throw new TimeoutException("the ground never streamed in");
            yield return 0;
        }
        for (int i = 0; i < 10; i++) yield return 0;
        foreach (int x in Harness.Start()) yield return x;
    }

    /// <summary>Waits a number of ticks with the hands off.</summary>
    public IEnumerable<int> Wait(int ticks)
    {
        for (int i = 0; i < ticks; i++) yield return 0;
    }

    /// <summary>
    /// Waits until the streamer has everything around the focus (screenshots: no half-loaded ground). Two ticks go by first: moved this tick, the
    /// sleeper is followed on the next, and until the streamer has read where they are now, what it says is of the place they left.
    /// </summary>
    public IEnumerable<int> UntilSettled(double timeout = 60)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (int x in Wait(2)) yield return x;
        while (!Game.Zone.Streamer.Settled && watch.Elapsed.TotalSeconds < timeout) yield return 0;
    }

    // ---- Looking ----------------------------------------------------------------------------

    /// <summary>The mouse movement that turns the view to look at a point this tick.</summary>
    public void Face(Vector3 point)
    {
        var s = Game.Survivor;
        // The look turns in the view's own frame (the eased walk frame, the ship's turn aboard or in its seat): that is where its
        // yaw and pitch are, whichever way up it stands in the zone's axes.
        Vector3 local = MathX.Unrotate(s.WorldViewFrame, (point - s.WorldEye()).Normalized().ToNumerics()).ToGodot();
        float yaw = MathF.Atan2(-local.X, -local.Z), pitch = MathF.Asin(Math.Clamp(local.Y, -1f, 1f));
        float dy = Mathf.Wrap(yaw - s.Yaw, -MathF.PI, MathF.PI);
        Controls.Look = new Vector2(-dy / Sensitivity, -(pitch - s.Pitch) / Sensitivity);
    }

    /// <summary>Turns to look at a point and holds the look for a few ticks.</summary>
    public IEnumerable<int> LookAt(Vector3 point, int ticks = 3)
    {
        for (int i = 0; i < ticks; i++)
        {
            Face(point);
            yield return 0;
        }
    }

    // ---- Walking ----------------------------------------------------------------------------

    /// <summary>
    /// Where the walks are going (<see cref="WalkTo"/>): the last place walked to, kept while the walks after it ask for somewhere
    /// within <see cref="SamePlace"/> of it (a deposit dug at, a block walked round), so asking again is never getting nearer.
    /// </summary>
    public Vector3? Heading { get; private set; }

    /// <summary>The nearest on the flat the walks have got to <see cref="Heading"/>, m.</summary>
    public float Nearest { get; private set; }

    /// <summary>
    /// How many times a walk has got <see cref="NearerBy"/> nearer to where it is going than it had ever been: a walk getting
    /// somewhere, not merely moving (a stall guard reads it, LoopTest's).
    /// </summary>
    public int Nearer { get; private set; }

    const float SamePlace = 8f, NearerBy = 2f;

    /// <summary>The walks going to a point: a new place to go starts from how far off it is now; the same place again keeps how near they got.</summary>
    void Heads(Vector3 target)
    {
        if (Heading is Vector3 h && new Vector2(h.X - target.X, h.Z - target.Z).Length() <= SamePlace) return;
        Heading = target;
        Nearest = new Vector2(target.X - Game.Survivor.WorldFeet.X, target.Z - Game.Survivor.WorldFeet.Z).Length();
    }

    /// <summary>
    /// Walks (sprinting when there is stamina) to within a distance of a point, jumping and using
    /// the jetpack over anything that stops it. Returns when there, or after the time limit.
    /// </summary>
    public IEnumerable<int> WalkTo(Vector3 target, float within, float seconds = 90f, bool sprint = true, bool dig = true, bool hop = true)
    {
        // The menu takes the mouse: close it to look where you walk.
        if (Game.Menu.IsOpen)
        {
            Controls.Tap(Key.Tab);
            yield return 0;
        }
        int ticks = (int)(seconds * Engine.PhysicsTicksPerSecond);
        float stuck = 0f, jet = 0f, best = float.MaxValue, noProgress = 0f, side = 0f, sideFor = 0f;
        bool sideLeft = false;
        bool digging = false, surfaced = false;
        int climbs = 0;
        Vector3 last = Game.Survivor.WorldFeet;
        for (int i = 0; i < ticks; i++)
        {
            // Set down and still held by the game till the ground round them collides: the walk starts when they're let go
            // (a player waits too; counted as stuck it would hop and sidestep off the way before the first step).
            if (Game.Survivor.HeldAt != null)
            {
                yield return 0;
                continue;
            }
            Vector3 feet = Game.Survivor.WorldFeet;
            // Down in the bunker (fallen into its stairwell from the side, say) and going
            // somewhere above: up its stairs first, as a person would.
            // Back inside and getting nowhere (the way on dug back down into the chamber, against its pods), out by the way
            // out again, as a player would. A few times: if its way out doesn't take you (a bank at the head of the stairs),
            // the walk's own hops and digging must.
            if (!_following && climbs < 3 && (climbs == 0 || noProgress > 2f) && Game.Bunker is Slice.Start.Bunker b && b.Below(feet, Game.Zone) && !b.Below(target, Game.Zone))
            {
                climbs++;
                noProgress = 0f;
                Controls.Hold(Key.W, false);
                Controls.Hold(Key.Space, false);
                foreach (int x in ClimbOut(b)) yield return x;
                continue;
            }
            Vector3 to = target - feet;
            float flat = new Vector2(to.X, to.Z).Length();
            // (Nearer than the walks to this place have ever been, by a step a stuck body's hops and slides don't make; a walk up
            // the bunker's stairs on the way went somewhere else, so this place starts again from here.)
            Heads(target);
            if (flat < Nearest - NearerBy)
            {
                Nearest = flat;
                Nearer++;
            }
            if (flat <= within) break;
            Face(new Vector3(target.X, Game.Survivor.WorldEye().Y, target.Z));
            Controls.Hold(Key.W);
            Controls.Hold(Key.Shift, sprint && Game.Suit.Vitals.Stamina > 30);
            float moved = (feet - last).Length();
            last = feet;
            // (A cryopod holds whoever moves to step out till its lid has slid round: waiting there is no snag.)
            stuck = moved < 0.02f && Game.Survivor.HeldIn == null ? stuck + 1f / 60f : 0f;
            // Stuck against something: a hop on the jetpack, or on the stairs only a little jump.
            if (stuck > 0.4f && jet <= 0f)
            {
                jet = hop ? 0.7f : 0.12f;
                if (_following)
                {
                    StairJumps++;
                    GD.Print($"  (stuck on the bunker's way at {feet} toward {target}: {Probe(feet)})");
                }
            }
            // Getting nowhere for a while (a pit, a bank too steep): dig a way out ahead with the
            // Sleeper tool, as a player in a hole would.
            if (flat < best - 0.5f) { best = flat; noProgress = 0f; }
            else noProgress += 1f / 60f;
            bool canDig = dig && Game.Pack.Hand == Slice.Items.HandKind.Tool && Game.Tool.Mode == Slice.Player.ToolMode.Gather;
            // Under the ground with the way on far off (a cave walked or fallen into, a pit dug): up out of it first, at once;
            // on through the dark the walk only finds deeper caves, and ore nobody can reach.
            if (canDig && !surfaced && !_following && Below() > 2.5f && flat > 20f
                && !(Game.Bunker is Slice.Start.Bunker inside && inside.Below(feet, Game.Zone)))
            {
                surfaced = true;
                foreach (int x in Surface(target)) yield return x;
                GD.Print($"  (up out of the ground at {feet}: to {Game.Survivor.WorldFeet}, {Below():F1} m under, dead {Game.Suit.Dead})");
                best = float.MaxValue;
                continue;
            }
            digging = canDig && noProgress > 2f;
            // Nose to a tree or wedged under a parked hull, with nothing to dig with, or hopped up into a tree's limbs (digging
            // can't help up there): back off and sidestep, further each time, as a player would.
            bool upATree = feet.Y - Game.Zone.Grounds.Natural(feet.X, feet.Z) > 1.5f && !Game.Survivor.Body.OnFloor;
            if ((!canDig || upATree) && !_following && noProgress > 1.5f && side <= 0f)
            {
                sideFor += 0.8f;
                side = sideFor;
                sideLeft = !sideLeft;
                if (FallsAway(feet, Sidestep(sideLeft, true))) sideLeft = !sideLeft;
            }
            // Never back or sideways off an edge: on toward the place from there. And getting nearer counts afresh from where a sidestep
            // ends: against the nearest it got before (a hull it can't get into, say) every step back would be no progress, and
            // it would sidestep again before it was back, further each time, till it was off somewhere else.
            if (side > 0f)
            {
                if (FallsAway(feet, Sidestep(sideLeft, side > sideFor - StepBack))) side = 0f;
                best = flat;
                noProgress = 0f;
            }
            Controls.Hold(Key.W, side <= 0f);
            Controls.Hold(Key.S, side > sideFor - StepBack && side > 0f);
            Controls.Hold(Key.A, side > 0f && sideLeft);
            Controls.Hold(Key.D, side > 0f && !sideLeft);
            side -= 1f / 60f;
            if (digging) Face(feet + new Vector3(to.X, 0f, to.Z).Normalized() * 1.6f + Vector3.Up * 0.7f);
            // (Only at something to work: with nothing in reach the blast would go off into the air, loud, every pulse.)
            Controls.Primary = digging && (Game.Tool.HasTarget || Game.Tool.OnPlace || Game.Tool.OnTell);
            // Over an edge: the jetpack brakes the fall, as a careful player would.
            bool falling = !Game.Survivor.Body.OnFloor && Game.Survivor.Body.InParentVelocity.Y < -5f;
            // Down in a hole, the way on well above: up on the jetpack, as a player would.
            bool climb = hop && target.Y - feet.Y > 2.5f && flat < 20f;
            // A held Space jumps once: on the ground again, let go a tick to press it afresh, as a player would.
            Controls.Hold(Key.Space, (jet > 0f || falling || climb) && !(Controls.IsHeld(Key.Space) && Game.Survivor.Body.OnFloor));
            jet -= 1f / 60f;
            yield return 0;
        }
        if (digging) Controls.Primary = false;
        Controls.Hold(Key.W, false);
        Controls.Hold(Key.S, false);
        Controls.Hold(Key.A, false);
        Controls.Hold(Key.D, false);
        Controls.Hold(Key.Shift, false);
        Controls.Hold(Key.Space, false);
        for (int i = 0; i < 20; i++) yield return 0;
    }

    /// <summary>The most the ground may rise or fall in a <see cref="Stride"/>, m: what the walker climbs. Off more it slides, and can't climb back.</summary>
    public const float Drop = 2.3f, Stride = 3f;

    /// <summary>Whether the ground falls away within two strides of a point that way.</summary>
    bool FallsAway(Vector3 from, Vector3 way)
    {
        float H(float d) => Game.Zone.Grounds.Natural(from.X + way.X * d, from.Z + way.Z * d);
        return H(0f) - H(Stride) > Drop || H(Stride) - H(2f * Stride) > Drop;
    }

    /// <summary>How long a sidestep begins with S held too, s.</summary>
    const float StepBack = 0.5f;

    /// <summary>The way a sidestep goes on the flat: A or D, with S as it begins.</summary>
    Vector3 Sidestep(bool left, bool back)
    {
        Vector3 ahead = (Game.Survivor.WorldLook() with { Y = 0f }).Normalized(), aside = left ? Vector3.Up.Cross(ahead) : ahead.Cross(Vector3.Up);
        return back ? (aside - ahead).Normalized() : aside;
    }

    /// <summary>
    /// Straight at a point with W held, looking at it: no hop, sidestep or digging, as a player walks into whatever is in the way.
    /// Returns within a distance of it on the flat, or after the ticks.
    /// </summary>
    public IEnumerable<int> WalkStraight(Vector3 target, float within, int ticks)
    {
        for (int t = 0; t < ticks && new Vector2(target.X - Game.Survivor.WorldFeet.X, target.Z - Game.Survivor.WorldFeet.Z).Length() > within; t++)
        {
            Face(new Vector3(target.X, Game.Survivor.WorldEye().Y, target.Z));
            Controls.Hold(Key.W);
            yield return 0;
        }
        Controls.Hold(Key.W, false);
    }

    /// <summary>How far the feet are under the ground's own surface (in a cave, a pit dug, a shell hole), m.</summary>
    public float Below()
    {
        Vector3 feet = Game.Survivor.WorldFeet;
        return Game.Zone.Grounds.Natural(feet.X, feet.Z) - feet.Y;
    }

    /// <summary>
    /// Under the ground (a cave walked or fallen into, a pit dug): up out of it onto the open ground, a shaft dug up at a
    /// slant the way the ground over it is lowest (out of a hillside, never into it), toward where it is going on level ground,
    /// and climbed on the jetpack, as a player would. Returns on the surface, or after the time limit.
    /// </summary>
    public IEnumerable<int> Surface(Vector3 toward, float seconds = 60f)
    {
        Vector3 start = Game.Survivor.WorldFeet;
        var to = new Vector2(toward.X - start.X, toward.Z - start.Z);
        to = to.LengthSquared() > 0.01f ? to.Normalized() : Vector2.Zero;
        Vector3 ahead = Vector3.Forward;
        float lowest = float.MaxValue;
        for (int k = 0; k < 8; k++)
        {
            var d = Vector2.FromAngle(k * MathF.PI / 4f);
            float h = Game.Zone.Grounds.Natural(start.X + d.X * 6f, start.Z + d.Y * 6f) - 0.5f * d.Dot(to);
            if (h < lowest) { lowest = h; ahead = new Vector3(d.X, 0f, d.Y); }
        }
        for (int i = 0; i < seconds * Engine.PhysicsTicksPerSecond && Below() > 1.5f && !Game.Suit.Dead; i++)
        {
            // The face just ahead, a body's height of it and the roof over it in turn, never the end of a bore the beam
            // has run on into: a passage to climb, not a pinhole.
            Vector3 feet = Game.Survivor.WorldFeet;
            Face(feet + ahead * 1.2f + Vector3.Up * (1f + i / 20 % 3));
            var cell = Game.Tool.Target;
            Controls.Primary = Game.Tool.HasTarget && Game.Survivor.WorldEye().DistanceTo(new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f)) < 3f;
            Controls.Hold(Key.W);
            // Up on the jetpack while the tanks hold more than a third, the rest kept to brake a drop back down the shaft.
            var legs = Game.Survivor.Legs;
            bool falling = !Game.Survivor.Body.OnFloor && Game.Survivor.Body.InParentVelocity.Y < -4f;
            bool lift = legs.JetpackFuel > legs.JetpackFuelMax * 0.35f;
            Controls.Hold(Key.Space, (lift || falling) && !(Controls.IsHeld(Key.Space) && Game.Survivor.Body.OnFloor));
            yield return 0;
        }
        Controls.Primary = false;
        Controls.Hold(Key.W, false);
        Controls.Hold(Key.Space, false);
        yield return 0;
    }

    /// <summary>
    /// Up to a point on ground too steep to stand on, where the walker slides off below it: over it
    /// on the jetpack, looking at it, pressing whenever within reach, again when the tanks are full.
    /// </summary>
    public IEnumerable<int> HopToward(Vector3 aim, float reach, float over, Func<bool> done, Action press)
    {
        for (int hop = 0; hop < 6 && !done(); hop++)
        {
            for (int i = 0; i < 240 && !done(); i++)
            {
                Face(aim);
                Vector3 eye = Game.Survivor.WorldEye();
                Controls.Primary = false;
                Controls.Hold(Key.W, new Vector2(aim.X - eye.X, aim.Z - eye.Z).Length() > 1.2f);
                Controls.Hold(Key.Space, eye.Y < aim.Y + over && !(Controls.IsHeld(Key.Space) && Game.Survivor.Body.OnFloor));
                if (i % 4 == 3 && eye.DistanceTo(aim) < reach) press();
                yield return 0;
            }
            Controls.ReleaseAll();
            if (done()) break;
            for (int i = 0; i < 600 && !Game.Survivor.Body.OnFloor; i++) yield return 0;
            for (int i = 0; i < 200; i++) yield return 0; // the jetpack fills again underfoot
        }
    }

    /// <summary>Presses a key for one tick.</summary>
    public IEnumerable<int> Tap(Key key)
    {
        Controls.Tap(key);
        yield return 0;
    }

    /// <summary>One click of the primary button on what is under the crosshair.</summary>
    public IEnumerable<int> Click()
    {
        Controls.PrimaryPressed = true;
        Controls.Primary = true;
        yield return 0;
        Controls.Primary = false;
        yield return 0;
    }

    /// <summary>Holds the primary button, looking at a point, for a while or until a condition holds.</summary>
    public IEnumerable<int> HoldPrimary(Vector3? at, int maxTicks, Func<bool> until = null)
    {
        for (int i = 0; i < maxTicks && !(until?.Invoke() ?? false); i++)
        {
            if (at is Vector3 p) Face(p);
            Controls.Primary = true;
            yield return 0;
        }
        Controls.Primary = false;
        yield return 0;
    }

    // ---- The Tab menu, by its own mouse --------------------------------------------------------

    /// <summary>Where a menu widget is (the menu lays itself out on its first input pass after opening).</summary>
    public IEnumerable<int> UntilWidget(string id, int ticks = 4)
    {
        for (int i = 0; i < ticks && Game.Menu.RectOf(id) == null; i++) yield return 0;
        if (Game.Menu.RectOf(id) == null)
            throw new InvalidOperationException($"no widget '{id}' on the menu (tab {Game.Menu.Tab}; {string.Join(", ", Game.Menu.Root.WidgetIds.Where(w => !w.StartsWith("bag:") && !w.StartsWith("bar:")).Take(40))})");
    }

    /// <summary>Moves the mouse onto a menu widget and clicks it (Shift held for a quick move).</summary>
    public IEnumerable<int> ClickWidget(string id, bool shift = false)
    {
        foreach (int x in UntilWidget(id)) yield return x;
        foreach (int x in ClickAt(Game.Menu.RectOf(id).Value.GetCenter(), shift)) yield return x;
    }

    /// <summary>
    /// Shift+E at the replicator aimed at. With a list of foods one of <paramref name="item"/> is picked from it, and the list shut again:
    /// <paramref name="shown"/> runs while it is up, <paramref name="said"/> is told what the pick said.
    /// </summary>
    public IEnumerable<int> MakeFood(string item, Action<string> said = null, Action shown = null)
    {
        Controls.Hold(Key.Shift);
        foreach (int x in Tap(Key.E)) yield return x;
        Controls.Hold(Key.Shift, false);
        foreach (int x in Wait(2)) yield return x;
        if (Game.Opened?.Foods is not { } maker) yield break;
        foreach (int x in Wait(4)) yield return x;
        shown?.Invoke();
        foreach (int x in ClickWidget($"order:foods:{item}:1")) yield return x;
        foreach (int x in Wait(4)) yield return x;
        said?.Invoke(maker.Last?.Message ?? "");
        Game.Menu.Close();
        foreach (int x in Wait(2)) yield return x;
    }

    /// <summary>Moves the menu's mouse to a point and clicks there (a body on a map: not a widget of its own).</summary>
    public IEnumerable<int> ClickAt(Vector2 at, bool shift = false)
    {
        Controls.Mouse = at;
        Controls.Hold(Key.Shift, shift);
        yield return 0;
        Controls.PrimaryPressed = true;
        Controls.Primary = true;
        yield return 0;
        Controls.Primary = false;
        Controls.PrimaryReleased = true;
        yield return 0;
        Controls.Hold(Key.Shift, false);
        yield return 0;
    }

    /// <summary>Clicks a menu widget with Ctrl and/or Shift held (selection).</summary>
    public IEnumerable<int> ClickWidgetWith(string id, bool ctrl = false, bool shift = false)
    {
        foreach (int x in UntilWidget(id)) yield return x;
        Controls.Mouse = Game.Menu.RectOf(id).Value.GetCenter();
        Controls.Hold(Key.Ctrl, ctrl);
        Controls.Hold(Key.Shift, shift);
        yield return 0;
        Controls.PrimaryPressed = true;
        Controls.Primary = true;
        yield return 0;
        Controls.Primary = false;
        Controls.PrimaryReleased = true;
        yield return 0;
        Controls.Hold(Key.Ctrl, false);
        Controls.Hold(Key.Shift, false);
        yield return 0;
    }

    /// <summary>Two quick clicks on a menu widget (a double-click).</summary>
    public IEnumerable<int> DoubleClickWidget(string id)
    {
        foreach (int x in ClickWidget(id)) yield return x;
        foreach (int x in ClickWidget(id)) yield return x;
    }

    /// <summary>Drags from one widget to another with the right button held (half a stack; Ctrl: one); the wheel ticks change the amount on the way.</summary>
    public IEnumerable<int> RightDragWidget(string from, string to, bool ctrl = false, int wheel = 0)
    {
        foreach (int x in UntilWidget(from)) yield return x;
        foreach (int x in UntilWidget(to)) yield return x;
        Vector2 a = Game.Menu.RectOf(from).Value.GetCenter(), b = Game.Menu.RectOf(to).Value.GetCenter();
        Controls.Mouse = a;
        Controls.Hold(Key.Ctrl, ctrl);
        yield return 0;
        Controls.SecondaryPressed = true;
        Controls.Secondary = true;
        yield return 0;
        for (int i = 1; i <= 4; i++)
        {
            Controls.Secondary = true;
            Controls.Mouse = a.Lerp(b, i / 4f);
            if (i == 2) Controls.Wheel = wheel;
            yield return 0;
        }
        Controls.Secondary = false;
        Controls.SecondaryReleased = true;
        yield return 0;
        Controls.Hold(Key.Ctrl, false);
        yield return 0;
    }

    /// <summary>Holds the mouse over a widget with the left button held for a while (a drag in progress), then lets go over another.</summary>
    public IEnumerable<int> DragWidgetVia(string from, string via, int hoverTicks, string to)
    {
        foreach (int x in UntilWidget(from)) yield return x;
        foreach (int x in UntilWidget(via)) yield return x;
        Vector2 a = Game.Menu.RectOf(from).Value.GetCenter(), v = Game.Menu.RectOf(via).Value.GetCenter();
        Controls.Mouse = a;
        yield return 0;
        Controls.PrimaryPressed = true;
        Controls.Primary = true;
        yield return 0;
        for (int i = 1; i <= 4; i++)
        {
            Controls.Primary = true;
            Controls.Mouse = a.Lerp(v, i / 4f);
            yield return 0;
        }
        for (int i = 0; i < hoverTicks; i++)
        {
            Controls.Primary = true;
            yield return 0;
        }
        foreach (int x in UntilWidget(to)) yield return x;
        Controls.Mouse = Game.Menu.RectOf(to).Value.GetCenter();
        Controls.Primary = true;
        yield return 0;
        Controls.Primary = false;
        Controls.PrimaryReleased = true;
        yield return 0;
        yield return 0;
    }

    /// <summary>Right-clicks a menu widget (splits a stack).</summary>
    public IEnumerable<int> RightClickWidget(string id)
    {
        foreach (int x in UntilWidget(id)) yield return x;
        Controls.Mouse = Game.Menu.RectOf(id).Value.GetCenter();
        yield return 0;
        Controls.SecondaryPressed = true;
        Controls.Secondary = true;
        yield return 0;
        Controls.Secondary = false;
        Controls.SecondaryReleased = true;
        yield return 0;
    }

    /// <summary>Drags from one menu widget to another with the left button held, a few ticks on the way.</summary>
    public IEnumerable<int> DragWidget(string from, string to)
    {
        foreach (int x in UntilWidget(from)) yield return x;
        foreach (int x in UntilWidget(to)) yield return x;
        Vector2 a = Game.Menu.RectOf(from).Value.GetCenter(), b = Game.Menu.RectOf(to).Value.GetCenter();
        Controls.Mouse = a;
        yield return 0;
        Controls.PrimaryPressed = true;
        Controls.Primary = true;
        yield return 0;
        for (int i = 1; i <= 4; i++)
        {
            Controls.Primary = true;
            Controls.Mouse = a.Lerp(b, i / 4f);
            yield return 0;
        }
        Controls.Primary = false;
        Controls.PrimaryReleased = true;
        yield return 0;
        yield return 0;
    }

    // ---- Vessels ----------------------------------------------------------------------------

    /// <summary>Walks to the front of a structure's hatch (its -z side) and in through it, the way a player would.</summary>
    public IEnumerable<int> EnterThroughHatch(Vessel v, float depth = 1.2f)
    {
        Vector3 front = v.Body.InParentPoint(new N.Vector3(0f, 0f, -4.6f)).ToGodot();
        Vector3 inside = v.Body.InParentPoint(new N.Vector3(0f, 0.3f, -depth)).ToGodot();
        if (Game.Survivor.Aboard != v) foreach (int x in WalkTo(front, 0.6f, 30f)) yield return x;
        foreach (int x in WalkTo(inside, 0.4f, 10f)) yield return x;
    }

    /// <summary>Walks out of a structure through its hatch onto the ground in front of it.</summary>
    public IEnumerable<int> WalkOutOfHatch(Vessel v, float distance = 5f)
    {
        Vector3 inside = v.Body.InParentPoint(new N.Vector3(0f, 0.3f, -1.2f)).ToGodot();
        Vector3 outside = v.Body.InParentPoint(new N.Vector3(0f, 0f, -1.75f - distance)).ToGodot();
        foreach (int x in WalkTo(inside, 0.4f, 10f)) yield return x;
        foreach (int x in WalkTo(outside, 0.6f, 15f)) yield return x;
    }

    /// <summary>Walks the bunker's way out, from its chamber up the stairwell to the ground beyond. A scene that is still down there fails: whatever it judges next, it judges in the wrong place.</summary>
    public IEnumerable<int> ClimbOut(Slice.Start.Bunker b)
    {
        // From one of its side rooms, by that room's door first: the way out starts at the cryopods.
        if (b.SideDoor(Game.Survivor.WorldFeet) is PlanetSurface.Poi.BuriedPlan.Doorway side)
            foreach (int x in Follow(new[] { b.Beside(side, 1.5f), b.Beside(side, -1.5f) }, "out of its side room")) yield return x;
        foreach (int x in Follow(b.WayOut(Game.PodOf(Game.Local)), "out")) yield return x;
        Vector3 feet = Game.Survivor.WorldFeet;
        GalHack.Testing.Checks.Check(feet.DistanceTo(b.Outside) < 2f, $"the walk out of the bunker ends on the ground beyond its stairs ({feet.DistanceTo(b.Outside):F1} m from there)");
    }

    /// <summary>Walks back down into the bunker, to just outside the cryopod.</summary>
    public IEnumerable<int> ClimbIn(Slice.Start.Bunker b) => Follow(b.WayOut(Game.PodOf(Game.Local)).Reverse().ToList(), "in");

    bool _following;

    /// <summary>Jumps the walker needed on the bunker's stairs and at its way out (there should be none).</summary>
    public int StairJumps;

    /// <summary>What is under and in front of the feet (a diagnostic for a snag).</summary>
    string Probe(Vector3 feet)
    {
        var space = Game.Zone.GetWorld3D().DirectSpaceState;
        Vector3 look = Game.Survivor.WorldLook();
        look.Y = 0f;
        look = look.Normalized();
        string Hit(Vector3 a, Vector3 b)
        {
            var h = space.IntersectRay(PhysicsRayQueryParameters3D.Create(a, b, GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull | GalHack.Physics.Layers.Props));
            return h.Count == 0 ? "nothing" : $"{(h["collider"].AsGodotObject() as Node)?.GetPath().ToString() ?? "something freed"} at {((Vector3)h["position"]).Y - feet.Y:+0.00;-0.00}/{((Vector3)h["position"]).DistanceTo(a):F2} m";
        }
        Vector3 q = feet + look * 0.6f;
        var store = Game.Zone.Planet.Terrain.Store;
        string column = string.Join("", Enumerable.Range(-2, 5).Select(dy => store.MaterialAt(new TerrainDigging.Terrain.Int3((int)MathF.Floor(q.X), (int)MathF.Floor(feet.Y) + dy, (int)MathF.Floor(q.Z))) == TerrainDigging.Terrain.CellMaterial.Air ? "." : "#"));
        return $"natural ground 0.6 m ahead {Game.Zone.Grounds.Natural(q.X, q.Z) - feet.Y:+0.00;-0.00}, cells there from {(int)MathF.Floor(feet.Y) - 2} up: {column}; down {Hit(feet + Vector3.Up * 0.5f, feet + Vector3.Down * 1f)}; ahead at 0.1 m {Hit(feet + Vector3.Up * 0.1f, feet + Vector3.Up * 0.1f + look * 0.8f)}, at 0.4 m {Hit(feet + Vector3.Up * 0.4f, feet + Vector3.Up * 0.4f + look * 0.8f)}, at 0.7 m {Hit(feet + Vector3.Up * 0.7f, feet + Vector3.Up * 0.7f + look * 0.8f)}; ground 0.6 m ahead {Hit(feet + look * 0.6f + Vector3.Up * 1.5f, feet + look * 0.6f + Vector3.Down * 1f)}";
    }

    /// <summary>Walks a way through the bunker, waypoint by waypoint from the one nearest, with no hop and nothing dug.</summary>
    public IEnumerable<int> Follow(IReadOnlyList<Vector3> way, string what)
    {
        _following = true;
        // From the waypoint nearest where you are (part way up the stairs, say).
        int first = 0;
        Vector3 here = Game.Survivor.WorldFeet;
        for (int i = 1; i < way.Count; i++)
            if (way[i].DistanceTo(here) < way[first].DistanceTo(here)) first = i;
        for (int i = first; i < way.Count; i++)
        {
            // At a walk, as a player takes stairs; again if it slid past.
            for (int tries = 0; tries < 3; tries++)
            {
                // No hops on the stairs: a jump there lands on the kerb or the roof beside them.
                foreach (int x in WalkTo(way[i], 0.45f, 30f, sprint: false, dig: false, hop: false)) yield return x;
                Vector3 at = Game.Survivor.WorldFeet;
                if (new Vector2(at.X - way[i].X, at.Z - way[i].Z).Length() <= 0.8f) break;
            }
            Vector3 f = Game.Survivor.WorldFeet;
            if (new Vector2(f.X - way[i].X, f.Z - way[i].Z).Length() > 0.8f || MathF.Abs(f.Y - way[i].Y) > 1.3f)
                GD.Print($"  (the way {what}: short of waypoint {i} of {way.Count} at {way[i]}: feet {f}, on floor {Game.Survivor.Body.OnFloor})");
        }
        _following = false;
    }

    /// <summary>On the open ground (not down in the bunker).</summary>
    public bool OnSurface => Game.Survivor.WorldFeet.Y > Game.Zone.Grounds.Natural(Game.Survivor.WorldFeet.X, Game.Survivor.WorldFeet.Z) - 1.0f;

    /// <summary>What stands in the way of the feet, ankle and chest high, along the look.</summary>
    IEnumerable<string> Blockers()
    {
        Vector3 feet = Game.Survivor.WorldFeet, look = Game.Survivor.WorldLook() with { Y = 0f };
        foreach (float up in new[] { 0.3f, 1.2f })
        {
            var r = Game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(feet + Vector3.Up * up, feet + Vector3.Up * up + look.Normalized() * 2f));
            yield return r.Count == 0 ? "clear" : $"{(r["collider"].AsGodotObject() as Node)?.GetPath().ToString() ?? "a body with no node"} at {((Vector3)r["position"]).DistanceTo(feet + Vector3.Up * up):F1} m";
        }
    }

    /// <summary>Walks up to a vessel's seat and takes it.</summary>
    public IEnumerable<int> Board(Vessel v)
    {
        Vector3 seat = v.Body.InParentPoint(v.Seat.Value).ToGodot();
        // Never digging: the hull in the way isn't a bank to dig through, and a hole beside a landed vessel wakes it.
        foreach (int x in WalkTo(seat, 1.6f, 30f, dig: false)) yield return x;
        // The hull or a slope can keep the seat out of reach from the ground: up on the jetpack, as a player would.
        float Reach() => v.NearestChair(Game.Survivor.WorldEye(), out _);
        IEnumerable<int> Up(float eye)
        {
            for (int i = 0; i < 240 && Reach() > 2.8f; i++)
            {
                Face(seat);
                Controls.Hold(Key.W);
                Controls.Hold(Key.Space, Game.Survivor.WorldEye().Y < eye);
                yield return 0;
            }
            Controls.Hold(Key.W, false);
            Controls.Hold(Key.Space, false);
            foreach (int x in LookAt(seat, 4)) yield return x;
        }
        foreach (int x in Up(seat.Y + 0.8f)) yield return x;
        if (Reach() > 3.2f) GD.Print($"  (boarding the {v.Name}: the eye at {Game.Survivor.WorldEye()} is {Reach():F1} m from its chair at {seat}; feet {Game.Survivor.WorldFeet}, ground {Game.Zone.Grounds.Natural(Game.Survivor.WorldFeet.X, Game.Survivor.WorldFeet.Z):F2}, on the floor {Game.Survivor.Body.OnFloor}, bike {Game.Survivor.OnBike != null}, seated {Game.Survivor.Seated?.Name}, menu {Game.Menu.IsOpen}, dead {Game.Suit.Dead}, hit {string.Join(" / ", Blockers())})");
        foreach (int x in Tap(Key.F)) yield return x;
        for (int i = 0; i < 5; i++) yield return 0;
        // The walk ended out of reach (on a hull or a ruin, or walled off from the seat): round the craft to open ground beside the seat, on the
        // side nearer first, straight up there clear of the hull, and in to the seat from over what is in the way: at the seat's own height on
        // each side, then over the top of the whole craft. (Held forward from the ground they go in under a hull, and it stops them there.)
        var (lo, hi) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize;
        var hull = new Rect2((lo.X - 0.5f) * cell, (lo.Z - 0.5f) * cell, (hi.X - lo.X + 1) * cell, (hi.Z - lo.Z + 1) * cell);
        for (int attempt = 0; attempt < 4 && Game.Survivor.Seated != v; attempt++)
        {
            seat = v.ToWorld(v.Seat.Value);
            N.Vector3 from = v.Body.InParentToLocal(Game.Survivor.WorldFeet.ToNumerics());
            bool right = from.X > hull.GetCenter().X != (attempt % 2 == 1);
            var beside = new Vector2(right ? hull.End.X + 1.2f : hull.Position.X - 1.2f, v.Seat.Value.Z);
            Vector3 On(Vector2 p)
            {
                Vector3 at = v.ToWorld(new N.Vector3(p.X, 0f, p.Y));
                return at with { Y = Game.Zone.Grounds.Natural(at.X, at.Z) };
            }
            foreach (Vector2 p in Round(new Vector2(from.X, from.Z), beside, hull))
                foreach (int x in WalkTo(On(p), 0.6f, 15f, sprint: false, dig: false)) yield return x;
            Vector3 walked = Game.Survivor.WorldFeet;
            float eye = attempt < 2 ? seat.Y + 0.8f : v.ToWorld(new N.Vector3(0f, (hi.Y + 0.5f) * cell, 0f)).Y + 2f;
            for (int i = 0; i < 180 && Game.Survivor.WorldEye().Y < eye; i++)
            {
                Face(seat);
                Controls.Hold(Key.Space);
                yield return 0;
            }
            foreach (int x in Up(eye)) yield return x;
            float reach = Reach();
            string met = string.Join(" / ", Blockers()), over = Over();
            foreach (int x in Tap(Key.F)) yield return x;
            for (int i = 0; i < 5; i++) yield return 0;
            // Which side was tried, where the walk to it ended, and where the jetpack then took them: a miss says why.
            if (Game.Survivor.Seated != v)
                GD.Print($"  (boarding the {v.Name}, try {attempt + 1}: {On(beside).DistanceTo(walked):F1} m short of {On(beside)} on its {(right ? "right" : "left")} at {walked}, then to {Game.Survivor.WorldFeet}, {reach:F1} m from the chair, "
                    + $"under {over}, hit {met})");
        }
    }

    /// <summary>
    /// The points to walk through to get from one place to another round a craft standing between them (its outline on the ground, in its own
    /// frame): straight there where that misses it, else by one or two of its corners, a body's width off them, the shortest way. Straight there
    /// too from under it, where there is no way round yet.
    /// </summary>
    static List<Vector2> Round(Vector2 from, Vector2 to, Rect2 hull)
    {
        Rect2 near = hull.Grow(0.5f), off = hull.Grow(1.2f);
        bool Misses(Vector2 a, Vector2 b) => Enumerable.Range(0, 41).All(k => !near.HasPoint(a.Lerp(b, k / 40f)));
        Vector2[] corners = { off.Position, new(off.End.X, off.Position.Y), off.End, new(off.Position.X, off.End.Y) };
        var ways = new List<List<Vector2>> { new() { to } };
        ways.AddRange(corners.Select(c => new List<Vector2> { c, to }));
        ways.AddRange(corners.SelectMany(c => corners.Where(d => d != c).Select(d => new List<Vector2> { c, d, to })));
        float Length(List<Vector2> way) => way.Select((p, i) => p.DistanceTo(i == 0 ? from : way[i - 1])).Sum();
        return ways.Where(way => way.Select((p, i) => Misses(i == 0 ? from : way[i - 1], p)).All(ok => ok)).MinBy(Length) ?? ways[0];
    }

    /// <summary>What is straight over the eye, and how far up; "open sky" when nothing is.</summary>
    string Over()
    {
        Vector3 eye = Game.Survivor.WorldEye();
        var hit = Game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, eye + Vector3.Up * 20f, GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull | GalHack.Physics.Layers.Props));
        return hit.Count == 0 ? "open sky" : $"{(hit["collider"].AsGodotObject() as Node)?.Name} {((Vector3)hit["position"]).Y - eye.Y:F1} m up";
    }

    public void ReleaseAll() => Controls.ReleaseAll();
}
