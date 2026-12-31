using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Worlds;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// To the moon and down, headless, by the game's own controls: the sleeper builds the Skiff, flies
/// it up out of the atmosphere, on out of high orbit to the start world's nearest moon (a light one, in its orbit world: no
/// moon is made for a start, so fresh starts of the run's kind are rolled by their place alone till one has it), the moon becoming the body below
/// on the way (it carries the Skiff along in its reach), descends through the moon's own crossing onto its generated surface, and
/// lands there on its gear. No loading screen anywhere: every crossing is the game's seamless one.
///
/// It checks the start system meets what it carries and the moon's speed, the flight
/// readout (no world altitude in open space: speed and the nearest body), that the moon never
/// vanishes on the way (its far look hands over to its own globe, the two painted alike), the body below
/// handed over, the crossing's mapping, the landing, the moon's world (its gravity, its own air or none,
/// its sky the system seen from it), a stride on it stopping as on a planet, its markers its own,
/// the climb back off it, the world the body below again, and frame times on the way out. Then
/// the same down onto a second moon: every moon you can fly to has a surface of its own.
///
/// Setting up is the one shortcut, printed when it happens: the Skiff's parts are handed over and
/// the tech tree opened; and the cruise out to the second moon is skipped (the Skiff set inside its
/// reach). Fresh world every run.
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/MoonTest.tscn
/// </summary>
public partial class MoonTest : Node
{
    const int WatchdogMinutes = 26;
    Game.Game _game;
    Driver _drive;
    Pilot _pilot;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Vessel _skiff;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }




    IEnumerable<int> Scenario()
    {
        if (WorldChoice.Tested.WithMoon(light: 2).FirstOrDefault() is not { } world) yield break; // (no two light moons in the start world's orbit world: the set-up miss, failed by name)
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world, LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "moon-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        _pilot = _drive.Pilot;
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"world: {_game.World}");
        Harness.Spare(_game, "the way to the moon and its ground are the subject here, not the body: the Skiff's seat is open, and a moon without air can stand at -149 °C");

        TheSystem();
        Light();
        foreach (int x in BuildSkiff()) yield return x;
        if (_skiff == null) yield break;
        foreach (int x in ClimbOut()) yield return x;
        if (!_game.InOrbit) yield break;
        foreach (int x in HandsInOrbit()) yield return x;
        if (_game.Survivor.Seated != _skiff) yield break;
        Celestial moon = null;
        foreach (int x in ToTheMoon()) yield return x;
        if (_game.Spaceflight.Here != (moon = _game.Orbit.Moon)) yield break;
        foreach (int x in DownOnto(moon)) yield return x;
        if (_game.Survivor.Seated != _skiff) yield break;
        foreach (int x in BackUp()) yield return x;
        if (_game.Spaceflight.Here != _game.Orbit.Home) yield break;
        Celestial next = null;
        foreach (int x in ToAnotherMoon(c => next = c)) yield return x;
        if (next != null && _game.Spaceflight.Here == next) foreach (int x in DownOnto(next)) yield return x;
    }

    /// <summary>Down through a moon's crossing, landed on its gear, out across its ground and back in the seat.</summary>
    IEnumerable<int> DownOnto(Celestial moon)
    {
        foreach (int x in Descent(moon)) yield return x;
        if (_game.Zone != moon.Surface) yield break;
        foreach (int x in Landing(moon)) yield return x;
        foreach (int x in StepOut(moon)) yield return x;
    }

    // ---- The system's promise -------------------------------------------------------------------

    void TheSystem()
    {
        GD.Print("-- the moon in the system --");
        var model = _game.Surface.Planet.StarSystem;
        var moon = WorldChoice.MoonOf(_game.Place);
        Check(model.Meets(_game.Place.Set) == null, $"a start system: {model.Meets(_game.Place.Set) ?? "everything it promises"}");
        // It goes round its world at no more than the system's cap.
        double day = _game.Surface.Planet.Sky.DayMinutes * 60.0, round = Math.Tau * moon.Orbit / (moon.Period * day);
        Check(round <= StarSystem.MoonSpeedCap + 1e-6, $"it goes round the world at {round:F1} m/s, within the {StarSystem.MoonSpeedCap:F0} m/s every moon keeps to (a {moon.Period:F2} day month of {day / 60:F0} minute days)");
    }

    // ---- Its light -----------------------------------------------------------------------------

    /// <summary>
    /// The bodies in the sky are lit by the true sun, the light that lights their globes up close, so
    /// their phases are right; and a body in another's shadow darkens point by point: an umbra with a
    /// soft penumbra, found on the system's own clock (the moon if it has one soon, else any body).
    /// </summary>
    void Light()
    {
        GD.Print("-- the moon's light --");
        SkyRig sky = _game.Surface.Sky;
        StarSystem m = sky.Model;
        var mat = (ShaderMaterial)sky.Environment.Sky.SkyMaterial;
        double now = sky.Days;
        _game.ClockScale = 0;
        sky.Track();
        int count = (int)mat.GetShaderParameter("moon_count"), near = 0;
        Vector3[] dirs = mat.GetShaderParameter("moon_dir").AsVector3Array(), lights = mat.GetShaderParameter("moon_light").AsVector3Array();
        float worst = 0f, most = 0f;
        for (int i = 0; i < count; i++)
        {
            Orbiter b = sky.Drawn.First(d => d.Direction.AngleTo(dirs[i]) < 1e-4f).Body;
            double apart = (m.Position(b, now) - m.Position(m.Home, now)).Length;
            if (apart > 1e6) continue; // a world round the star sees it from elsewhere
            near++;
            // Off ours by no more than the star's parallax between here and there (it is a few thousand km off).
            float parallax = Mathf.RadToDeg((float)Math.Asin((apart + m.Home.Radius) / (m.Position(m.Star, now) - m.Position(m.Home, now)).Length));
            float off = Mathf.RadToDeg(lights[i].AngleTo(sky.ToSun));
            if (off - parallax > worst - most || near == 1) (worst, most) = (off, parallax);
        }
        Check(near > 0 && worst <= most + 0.05f, $"the moons in the sky are lit from the sun's true direction, the one the scene lights their globes by: {near} of {count} bodies near, the worst {worst:F2} degrees off ours, within the star's parallax from there ({most:F2})");

        // An eclipse on the clock: the moon's, or the first body's any shadow covers.
        Orbiter nearest = WorldChoice.MoonOf(_game.Place);
        var bodies = new List<Orbiter> { nearest };
        bodies.AddRange(sky.Drawn.Select(d => d.Body).Where(b => b != nearest && b.Kind != OrbiterKind.GasGiant));
        Orbiter dark = null;
        double full = -1, partial = -1;
        double Covered(Orbiter b, double t) => m.EclipseAt(t, m.Position(b, t), b).Covered;
        bool DrawnAt(Orbiter b, double t)
        {
            Harness.Days(_game.Surface, t);
            sky.Track();
            return sky.Drawn.Any(e => e.Body == b);
        }
        foreach (Orbiter b in bodies)
        {
            double t = now;
            while (t < now + 40.0 && Covered(b, t) > 0.01) t += 0.001; // out of any shadow it is in now, first
            for (; t < now + 40.0 && full < 0; t += 0.001)
            {
                double covered = Covered(b, t);
                if (covered > 0.4 && partial < 0) partial = t;
                if (covered > 0.98) full = t;
            }
            if (full >= 0 && DrawnAt(b, full) && DrawnAt(b, partial)) { dark = b; break; } // (a body past the sky's slots at that moment is not drawn, so cannot be looked at)
            (full, partial) = (-1, -1);
        }
        if (dark == null)
        {
            Fail("no body in the sky passes through a shadow in 40 days");
            Harness.Days(_game.Surface, now);
            _game.ClockScale = 1;
            return;
        }
        // Its deepest: the middle of the time it is all in shadow (its first moment is the umbra's very edge).
        double over = full;
        while (over < full + 1.0 && Covered(dark, over + 0.001) > 0.98) over += 0.001;
        double deep = (full + over) / 2;
        (double Mid, double Centre, double Least, double Most) Across(double t)
        {
            Harness.Days(_game.Surface, t);
            sky.Track();
            Vector3[] d = mat.GetShaderParameter("moon_dir").AsVector3Array(), l = mat.GetShaderParameter("moon_light").AsVector3Array();
            Vector4[] c = mat.GetShaderParameter("moon_caster").AsVector4Array();
            float[] s = mat.GetShaderParameter("moon_sun").AsFloat32Array();
            int i = Array.FindIndex(d, x => x.AngleTo(sky.Drawn.First(e => e.Body == dark).Direction) < 1e-4f);
            // Over the disc as the shader lays it: the points of the face toward the eye.
            Vector3 east = d[i].Cross(MathF.Abs(d[i].Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized(), north = d[i].Cross(east);
            double least = 1, most = 0;
            for (float x = -0.9f; x <= 0.9f; x += 0.15f)
                for (float y = -0.9f; y <= 0.9f; y += 0.15f)
                {
                    if (x * x + y * y > 0.81f) continue;
                    double h = Shadowed(east * x + north * y - d[i] * MathF.Sqrt(1f - x * x - y * y), l[i], c[i], s[i]);
                    (least, most) = (Math.Min(least, h), Math.Max(most, h));
                }
            return (Shadowed(-d[i], l[i], c[i], s[i]), Shadowed(Vector3.Zero, l[i], c[i], s[i]), least, most);
        }
        var inside = Across(deep);
        var edge = Across(partial);
        // The shader's sums at the body's centre are the system's own eclipse there, and across the disc the shadow differs
        // point by point as its edge crosses; how sharp the edge is goes by the caster: a far one's penumbra (the star's size
        // from the body, times the caster's distance) is wider than the body, a near one's narrower.
        double offDeep = Math.Abs(inside.Centre - Covered(dark, deep)), offEdge = Math.Abs(edge.Centre - Covered(dark, partial));
        Check(inside.Centre > 0.9 && edge.Most - edge.Least > 0.1 && edge.Least < edge.Centre && edge.Centre < edge.Most && offDeep < 0.03 && offEdge < 0.03,
            $"{Charts.Tidy(dark.Name)} goes dark in {Charts.Tidy(m.EclipseAt(deep, m.Position(dark, deep), dark).By?.Name ?? "nothing")}'s shadow {deep - now:F2} days on, drawn point by point: {inside.Centre:P0} of the sun hidden at its centre at the deepest ({inside.Mid:P0} on the face toward the eye, a far moon being wider than the umbra); as the edge crosses it, {edge.Least:P0} to {edge.Most:P0} across the disc (umbra and penumbra); at its centre the sky's shadow and the system's agree within {Math.Max(offDeep, offEdge):P1}");
        Harness.Days(_game.Surface, now);
        _game.ClockScale = 1;
        sky.Track();
        GD.Print($"  (tracking the ground's sky: {TrackCost(sky.Track)})");
    }

    static PlanetSurface.Skies.D3 D3Of(N.Vector3 q) => new(q.X, q.Y, q.Z);

    /// <summary>What a call costs on the main thread: its mean and worst ms over 300 calls, and what it allocates.</summary>
    static string TrackCost(Action track)
    {
        track();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        double total = 0, worst = 0;
        for (int i = 0; i < 300; i++)
        {
            long at = Stopwatch.GetTimestamp();
            track();
            double ms = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
            (total, worst) = (total + ms, Math.Max(worst, ms));
        }
        return $"{total / 300:F3} ms a call, worst {worst:F3} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 300 / 1024.0:F1} KB allocated";
    }

    /// <summary>The sky shader's own shadow on a point of a body (sky.gdshader's shadowed()): the share of the sun its caster hides there.</summary>
    static double Shadowed(Vector3 g, Vector3 toSun, Vector4 caster, float sun)
    {
        Vector3 v = new Vector3(caster.X, caster.Y, caster.Z) - g;
        if (caster.W <= 0f || v.Dot(toSun) <= 0f) return 0.0;
        return StarSystem.Covered(sun, Math.Asin(Math.Min(caster.W / v.Length(), 1f)), Math.Atan2(v.Cross(toSun).Length(), v.Dot(toSun)));
    }

    // ---- Setting up ----------------------------------------------------------------------------

    IEnumerable<int> BuildSkiff()
    {
        GD.Print("-- the Skiff --");
        foreach (int x in _pilot.BuildSkiff(s => _skiff = s)) yield return x;
        AirCells.Give(_game);
        Check(_skiff?.Structure.Count == _game.StarterPlan.Count, $"the Skiff is built: {_skiff?.Structure.Count} of {_game.StarterPlan.Count} blocks");
        if (_skiff?.Structure.Count != _game.StarterPlan.Count) _skiff = null;
    }

    // ---- Up and out ----------------------------------------------------------------------------

    IEnumerable<int> ClimbOut()
    {
        GD.Print("-- up out of the atmosphere --");
        Vessel v = _skiff;
        foreach (int x in Stride((slid, speed) => _worldStride = slid)) yield return x;
        GD.Print($"  (on the world a stride let go at a walk carries on {_worldStride:F2} m)");
        foreach (int x in _pilot.Board(v)) yield return x;
        Check(_game.Survivor.Seated == v, "at the Skiff's controls");
        if (_game.Survivor.Seated != v) yield break;
        // Up through the band, the readout the world's altitude the whole way.
        bool altInBand = true;
        float bandTop = _game.Surface.Physics.Zone.Ceiling + OrbitRules.Shared.Crossing.Band;
        var climb = new ClimbWatch(_game, v);
        foreach (int x in _drive.Harness.Climb(() =>
                 {
                     climb.Tick();
                     if (_game.InOrbit && _game.Spaceflight.Band < 1f && _game.Orbit.Home.Height(v.Body.InParentPosition.ToGodot()) < bandTop - 5f) altInBand &= _game.Spaceflight.FlightLine(v).Contains("ALT");
                 })) yield return x;
        Check(climb.CrossedIn <= ClimbWatch.Within, $"it crossed into orbit within {ClimbWatch.Within:F0} s of Space held: {climb}");
        Check(altInBand, "near the world the flight readout gives its altitude");
        string line = _game.Spaceflight.FlightLine(v);
        Check(!line.Contains("ALT") && line.Contains("m/s"), $"over the band's top it gives no world altitude, only speed and the nearest body: '{line}'");
    }

    // ---- Out to the moon -----------------------------------------------------------------------

    IEnumerable<int> ToTheMoon()
    {
        GD.Print("-- out to the moon --");
        Vessel v = _skiff;
        OrbitZone orbit = _game.Orbit;
        foreach (int x in TowardTheMoon(_pilot, orbit, v)) yield return x; // over the limb, the moon ahead
        foreach (int x in ToMakingRange(_pilot, orbit, v)) yield return x; // and on to where its surface is made
        for (int i = 0; i < 60 * 180 && (orbit.Moon?.Ready != true || _game.Spaceflight.MoonSurface?.Made == null); i++) yield return 0;
        Celestial moon = orbit.Moon;
        Check(moon?.Ready == true && _game.Spaceflight.MoonSurface?.Made != null, $"the moon's surface was made off the main thread as the Skiff came within reach of it, and its globe painted from it ({_clock.Elapsed.TotalSeconds:F0} s in)");
        if (moon?.Ready != true) yield break;
        EveryMoon();
        var farLook = System.Threading.Tasks.Task.Run(() => BodySurfaces.Paint(moon.Body)); // as the skies paint it from afar
        // Over the moon's near side, a little over the top of its band.
        var (tx, tz) = moon.Map.MapPoint(moon.ToGlobe(v.Body.InParentPosition));
        float over = moon.Ceiling + orbit.Rules.Crossing.Band + 400f;
        Vector3 Above() => moon.ToWorld(moon.Map.Direction(tx, tz) * moon.RadiusFor(over)).ToGodot();
        float start = v.Body.InParentPosition.ToGodot().DistanceTo(Above());
        GD.Print($"  the moon is {start / 1000:F1} km off ({moon.Name}: radius {moon.GlobeRadius:F0} m)");
        // Solid from afar, ground or no ground: a ray from the Skiff meets each body at its true radius.
        void Solid(string when)
        {
            Vector3 from = v.Body.InParentPosition.ToGodot();
            foreach (Celestial c in orbit.Bodies)
            {
                var hit = _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, c.Centre, GalHack.Physics.Layers.World));
                float want = from.DistanceTo(c.Centre) - c.GlobeRadius, got = hit.Count > 0 ? from.DistanceTo((Vector3)hit["position"]) : float.NaN;
                Celestial first = hit.Count > 0 && hit["collider"].AsGodotObject() is Node n ? orbit.Bodies.FirstOrDefault(o => o.Sphere == n.GetParent()) : null;
                if (first != null && first != c) GD.Print($"  ({when}: {c.Name} stands behind {first.Name}, which the ray meets first)");
                else Check(first == c && MathF.Abs(got - want) < 2f + (c.Shift - c.ShiftWas).Length(), $"{when}: {c.Name} is solid at its true radius, its ground {(c.Surface?.Arrived == true ? "there" : "not there yet")} (a ray from the Skiff meets it {got:F0} m out, {want:F0} m expected, within the {(c.Shift - c.ShiftWas).Length():F0} m it goes in a tick)");
            }
            // The bodies near with no ground here (other moons, a giant and its moons): solid too, unless another stands in front.
            int met = 0, hidden = 0;
            foreach (var (body, shell) in orbit.OtherSolids)
            {
                Vector3 at = shell.GlobalPosition;
                var hit = _game.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, at, GalHack.Physics.Layers.World));
                if (hit.Count > 0 && hit["collider"].AsGodotObject() != shell) hidden++;
                else if (hit.Count > 0 && MathF.Abs(from.DistanceTo((Vector3)hit["position"]) - (from.DistanceTo(at) - (float)body.Radius)) < 6f) met++; // it moves on between ticks
            }
            Check(met + hidden == orbit.OtherSolids.Count, $"{when}: the {orbit.OtherSolids.Count} other bodies near with no ground here are solid at their true radius ({met} met by a ray, {hidden} behind another)");
        }
        Solid("from high orbit");
        var probe = new FrameProbe(this);
        var frames = new List<double>();
        var cpu = new List<double>();
        bool shown = true, nearestMoon = false;
        string lost = null;
        int handedOverAt = -1, tick = 0, worstAt = 0, sized = 0;
        float sizeOff = 0f;
        string sizeWhat = "";
        double worstCpu = 0;
        _game.Spaceflight.WorstSeamMs = _game.Spaceflight.WorstSkyMs = _game.Spaceflight.SkyMs = 0;
        _game.Spaceflight.SkyFrames = 0;
        float topSpeed = 0f;
        var watch = Stopwatch.StartNew();
        IEnumerator<int> fly = _pilot.FlyTo(v, Above, 30f, 400f).GetEnumerator(); // from where its surface was made, on
        while (fly.MoveNext())
        {
            tick++;
            frames.Add(probe.LastMs);
            cpu.Add(probe.LastCpuMs);
            if (probe.LastCpuMs > worstCpu) (worstCpu, worstAt) = (probe.LastCpuMs, tick);
            topSpeed = MathF.Max(topSpeed, v.Body.InParentVelocity.Length());
            if (!_game.Spaceflight.MoonInView(out string why) && lost == null) { shown = false; lost = why; }
            foreach (Celestial c in orbit.Bodies)
            {
                float off = SizeOff(_game, c, out string what);
                if (off > sizeOff) (sizeOff, sizeWhat) = (off, $"{c.Name}: {what}, {tick / 60f:F1} s out");
                sized++;
            }
            nearestMoon |= _game.Spaceflight.FlightLine(v).Contains(moon.Name.ToUpperInvariant());
            if (handedOverAt < 0 && _game.Spaceflight.Here == moon)
            {
                handedOverAt = tick;
                Solid("as the moon became the body below");
            }
            if (tick % 1200 == 0)
                GD.Print($"  ({tick / 60} s: {v.Body.InParentPosition.ToGodot().DistanceTo(Above()):F0} m to go at {v.Body.InParentVelocity.Length():F0} m/s, {moon.Height(v.Body.InParentPosition.ToGodot()):F0} m over the moon, over {_game.Spaceflight.Here.Name}, band {_game.Spaceflight.Band:F2}, in {_game.Zone.Name}, cpu {probe.LastCpuMs:F1} ms)");
            yield return fly.Current;
        }
        double seconds = watch.Elapsed.TotalSeconds;
        probe.Remove();
        // Judged on the main thread's own CPU time: the machine is shared with other runs, and their load shows in wall time only.
        static (double P95, double Worst) Spread(List<double> ms)
        {
            ms.Sort();
            return ms.Count == 0 ? (0, 0) : (ms[(int)(ms.Count * 0.95)], ms[^1]);
        }
        var (p95, worst) = Spread(cpu);
        var (wallP95, wallWorst) = Spread(frames);
        GD.Print($"  frame times on the way, CPU: 95th {p95:F1} ms, worst {worst:F1} ms at {worstAt / 60f:F0} s; wall: 95th {wallP95:F1} ms, worst {wallWorst:F1} ms; {frames.Count} frames, headless, machine shared");
        Spaceflight sf = _game.Spaceflight;
        GD.Print($"  (tracking the skies in orbit: {sf.SkyMs / Math.Max(sf.SkyFrames, 1):F3} ms a frame on average, worst {sf.WorstSkyMs:F2} ms, over {sf.SkyFrames} frames; space's sky alone {TrackCost(() => orbit.Space.Track(_game.Surface.Planet.StarSystem, sf.Below.Sky.Days, orbit.Home.Turn.ToBasis(), D3Of(orbit.Home.ToGlobe(v.Body.InParentPosition)), v.Body.InParentPosition.ToGodot()))})");
        GD.Print($"  (the seam and skies took at most {_game.Spaceflight.WorstSeamMs:F1} ms of a frame: {_game.Spaceflight.WorstSeamParts}; the moon arrived a piece a frame: {_game.Spaceflight.MoonSurface.ArriveSteps})");
        Check(v.Body.InParentPosition.ToGodot().DistanceTo(Above()) < 40f, $"flew {start / 1000:F1} km from high orbit to over the moon in {tick / 60f:F0} s of game time at up to {topSpeed:F0} m/s (its top in space {v.Stats.TopSpeedSpace:F0}) ({v.Body.InParentPosition.ToGodot().DistanceTo(Above()):F0} m off the point)");
        Check(handedOverAt > 0 && _game.Spaceflight.Here == moon, $"the moon became the body below on the way ({handedOverAt / 60f:F0} s out), carrying the Skiff along in its reach");
        Check(shown, $"the moon was in view every frame of the way, its far look handing over to its own globe ({lost ?? "never lost"})");
        Check(sized > 0 && sizeOff < 0.01f, $"every body was drawn at its true angular size every frame of the way, within 1%, so nothing pops ({sized} looks; the worst {sizeOff:P2} off{(sizeWhat == "" ? "" : ": " + sizeWhat)})");
        Check(nearestMoon, "the readout named the moon as the nearest body as it came near");
        Check(_game.Spaceflight.MoonSurface.Arrived, "its surface arrived ahead of the descent");
        Check(p95 < 16.7 && worst < 33.4, $"the flight keeps the frame budget in CPU time: 95th percentile {p95:F1} ms (budget 16.7), worst {worst:F1} ms (no frame dropped twice)");
        PaintedAlike(moon, farLook.Result);
    }

    /// <summary>Every moon that stays in its world's zone is a body of the orbit zone with a surface of its own, from its own spec (one farther out has its own world: FarMoonTest).</summary>
    void EveryMoon()
    {
        StarSystem model = _game.Surface.Planet.StarSystem;
        int inReach = model.Bodies.Count(b => b.Kind == OrbiterKind.Moon && b != model.Home && (b.Parent == model.Home || b.Parent == model.Neighbour)
                                              && WorldManager.Stays(OrbitRules.Shared, model.Home, b));
        List<Celestial> moons = _game.Orbit.Moons.ToList();
        string Of(Celestial c) => $"{c.Name}: {c.Body.Spec.Archetype}{(c.Body.Spec.Airless ? ", cratered, no air" : ", air")}, {c.Body.Spec.WidthKm} km, {c.Surface.Physics.Zone.Strength:F1} m/s²{(c.Surface.Making ? "" : ", not made yet")}";
        Check(moons.Count == inReach && moons[0] == _game.Orbit.Moon && moons.All(c => c.Surface is { IsOtherBody: true } s && s.Spec == c.Body.Spec && s.MakeLater),
            $"every moon that stays in this world is a body here with a surface of its own from its own spec, each made as you come near ({moons.Count} of {inReach}: {string.Join("; ", moons.Select(Of))})");
    }

    /// <summary>
    /// A moon's far look (as the skies paint it from afar) and its globe (painted from its own surface's map) agree in
    /// brightness and colour, so nothing pops as one hands over to the other: their mean colours over the sphere. Both
    /// are lit alike (the star's light and the dark round it, Burley's diffuse), so this is what is left to differ.
    /// </summary>
    void PaintedAlike(Celestial moon, Image far)
    {
        if (!moon.Body.Spec.Airless)
        {
            GD.Print($"  ({moon.Name} has air: its far look carries its clouds painted in, its globe draws them as a layer of their own, so the ground's paint is not compared)");
            return;
        }
        Vector3 a = Mean(far), b = Mean(moon.Painting.Result.Albedo);
        static float Lum(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
        float bright = Lum(b) / Lum(a);
        Vector3 tint = b / Lum(b) - a / Lum(a);
        float off = MathF.Max(MathF.Abs(tint.X), MathF.Max(MathF.Abs(tint.Y), MathF.Abs(tint.Z)));
        Check(MathF.Abs(bright - 1f) < 0.06f && off < 0.06f,
            $"{moon.Name}'s far look and its globe are painted alike: the globe {bright:P0} as bright, its colour {off:P1} off (linear means: far {a.X:F3} {a.Y:F3} {a.Z:F3}, globe {b.X:F3} {b.Y:F3} {b.Z:F3})");
    }

    /// <summary>A map image's mean linear colour over the sphere it wraps (each row by its share of the area).</summary>
    static Vector3 Mean(Image image)
    {
        int w = image.GetWidth(), h = image.GetHeight(), step = Math.Max(1, w / 256);
        Vector3 sum = Vector3.Zero;
        float weight = 0f;
        for (int y = 0; y < h; y += step)
        {
            float area = MathF.Cos(((y + 0.5f) / h - 0.5f) * MathF.PI);
            for (int x = 0; x < w; x += step)
            {
                Color c = image.GetPixel(x, y).SrgbToLinear();
                sum += new Vector3(c.R, c.G, c.B) * area;
                weight += area;
            }
        }
        return sum / weight;
    }

    /// <summary>
    /// How far the looks of a body drawn this frame stand off its true angular size, as a share (the worst of
    /// them): its own globe, and the sky's far look of it. True is its radius seen from the eye at its place in
    /// the zone, over the top of its band (under it the seam lays the land out flat, by design).
    /// </summary>
    internal static float SizeOff(Game.Game g, Celestial c, out string what)
    {
        string said = "";
        float worst = 0f;
        void Look(string name, float drawn, Vector3 eye)
        {
            float truth = MathF.Asin(MathF.Min(c.GlobeRadius / eye.DistanceTo(c.Centre), 1f)), off = MathF.Abs(drawn / truth - 1f);
            if (off > worst) (worst, said) = (off, $"{name} {Mathf.RadToDeg(drawn):F3} against {Mathf.RadToDeg(truth):F3} degrees");
        }
        if (c.Globe is { Visible: true, Hidden: false } globe && c.Height(globe.DrawnFrom) >= c.Ceiling + g.Orbit.Rules.Crossing.Band) Look("its globe", globe.Angular, globe.DrawnFrom);
        SpaceSky sky = g.Orbit.Space;
        if (!c.IsOrbitBody && sky.BodiesShown && sky.FadeOf(c.Body) > 0.002f)
            foreach (var (body, _, angular) in sky.Drawn)
                if (body == c.Body) Look("the far look", angular, sky.Eye);
        what = said;
        return worst;
    }

    /// <summary>Out over the world's limb on the moon's side first, if the world stands between: the moon may be over its far side.</summary>
    /// <summary>On from the world's limb straight at the nearest moon, to two thirds of the range its surface is made at (the eye within that of its ground).</summary>
    internal static IEnumerable<int> ToMakingRange(Pilot pilot, OrbitZone orbit, Vessel v)
    {
        Celestial moon = orbit.Moon;
        float within = orbit.Rules.Space.MakeMoonWithin * 0.67f;
        Vector3 Stand() => moon.Centre + (v.Body.InParentPosition.ToGodot() - moon.Centre).Normalized() * (moon.GlobeRadius + within);
        if (v.Body.InParentPosition.ToGodot().DistanceTo(moon.Centre) > moon.GlobeRadius + within)
            foreach (int x in pilot.FlyTo(v, Stand, 300f, 400f, through: true)) yield return x;
    }

    internal static IEnumerable<int> TowardTheMoon(Pilot pilot, OrbitZone orbit, Vessel v)
    {
        Celestial home = orbit.Home;
        Vector3 side = home.Centre + (orbit.Moon.Centre - home.Centre).Normalized() * (home.ShellRadius + 2500f);
        foreach (Vector3 way in OrbitTest.RoundTheGlobe(orbit.Home, v.Body.InParentPosition.ToGodot(), side))
            foreach (int x in pilot.FlyTo(v, () => way, 300f, 120f, through: true)) yield return x;
    }

    // ---- Down onto it --------------------------------------------------------------------------

    IEnumerable<int> Descent(Celestial moon)
    {
        GD.Print($"-- down through {moon.Name}'s crossing --");
        Vessel v = _skiff;
        var (tx, tz) = moon.Under(v.Body.InParentPosition.ToGodot());
        string alt = null;
        foreach (int x in _drive.Harness.Descend(moon, v, () =>
                 {
                     if (alt == null && _game.InOrbit && _game.Spaceflight.Band < 0.5f) alt = $"'{_game.Spaceflight.FlightLine(v)}' at {moon.Height(v.Body.InParentPosition.ToGodot()):F0} m over the moon";
                 })) yield return x;
        Check(alt != null && alt.Contains("ALT"), $"down in the moon's band the readout gives the moon's altitude: {alt}");
        SurfaceZone surface = moon.Surface;
        Check(_game.Zone == surface && v.Zone == surface && _game.Survivor.Seated == v, "down through its band it crossed onto the moon's own surface, in the seat, no loading screen");
        if (_game.Zone != surface) yield break;
        Crossing down = _game.Spaceflight.Crossings[^1];
        float before = moon.Height(down.PositionBefore.ToGodot());
        Check(MathF.Abs(before - down.PositionAfter.Y) < 0.01f && N.Vector3.Distance(N.Vector3.Transform(down.VelocityBefore, down.Frame), down.VelocityAfter) < 0.001f && down.Audit.Count == 0,
            $"carried across through its map's frame at ({down.MapX:F0}, {down.MapZ:F0}), {before:F2} m up before and {down.PositionAfter.Y:F2} after, in {down.Ms:F1} ms, nothing lost ({string.Join("; ", down.Audit)})");
        double dx = Math.Abs(down.MapX - tx);
        dx = Math.Min(dx, moon.Map.Width - dx);
        Check(Math.Sqrt(dx * dx + (down.MapZ - tz) * (down.MapZ - tz)) < 80, "it came in over the point it was over on the moon's globe");
    }

    IEnumerable<int> Landing(Celestial moon)
    {
        GD.Print("-- landing --");
        Vessel v = _skiff;
        SurfaceZone surface = _game.Zone;
        Vector3 pad = _drive.Harness.Pad(v.Body.InParentPosition.ToGodot(), 40f);
        float hurtBefore = v.Body.Damage;
        int t = 0;
        foreach (int x in _drive.Harness.Land(v, pad, () =>
                 {
                     if (++t % 600 == 0 && v.Controller is { } c)
                         GD.Print($"  ({t / 60} s: {v.AboveGround:F1} m up, moving {v.Body.InParentVelocity}, settling {c.Settling}, gear {c.Gear?.Attached}, ground {c.GroundDistance:F1} m under, {v.Body.InParentPosition.ToGodot().DistanceTo(pad):F0} m from the pad, asleep {v.Body.Asleep}, input {v.Flight.Input.Move} seated {v.Flight.Input.Seated} thrust {v.Flight.Input.AnyThrust}, tossed {v.Body.Tossed:F2}, in air {c.Zone.InAtmosphere} gravity {c.Zone.Gravity:F1}, in the seat {_game.Survivor.Seated == v} as {v.Roles.Pilot}, the controls' up {_game.Controls.Axis(Key.Space, Key.Ctrl)}, held {string.Join(",", new[] { Key.W, Key.A, Key.S, Key.D, Key.Space, Key.Ctrl, Key.Shift }.Where(k => _game.Controls.IsHeld(k)))})");
                 })) yield return x;
        Check(v.Controller?.Frozen == true && v.Body.Damage == hurtBefore && !_game.Suit.Dead, $"landed on {moon.Name} on its gear, undamaged, the sleeper alive at the controls (settled {v.Controller?.Frozen}, {v.AboveGround:F1} m up, damage {v.Body.Damage - hurtBefore:F2}, the suit's air at {_game.Suit.OxygenShare:P0})");
        var tilt = surface.Sky.Stars.Tilt;
        double apart = GlobeChecks.AngleBetween(tilt, _game.Surface.Sky.Stars.Tilt);
        double fromOrbit = GlobeChecks.AngleBetween(tilt, GalHack.Stars.SkyFrame.Tilt(_game.Spaceflight.FrameSeed(_game.Worlds.HomeStar)));
        Check(apart < 0.01f && fromOrbit < 0.01f, $"on {moon.Name} the galaxy stands as it does from the start world and its orbit: {apart:F2} and {fromOrbit:F2} degrees off");
        float g = surface.Physics.Zone.Strength, home = _game.Surface.Physics.Zone.Strength;
        float sized = home * surface.Spec.GravityScale / _game.Surface.Spec.GravityScale; // the owner's ladder by size (22 Nov): 0.2 g at 8 km
        Check(MathF.Abs(g - sized) < 0.01f, $"its gravity comes from its size: {g:F1} m/s² on a {surface.Planet.Width / 1000:F0} km moon, the world's {home:F1} on {_game.Surface.Planet.Width / 1000:F0} km");
        if (moon.Body.Spec.Airless)
            Check(surface.Weather.Sim.IsStill && surface.Planet.Sky.Density < SurfaceWeather.NoAir && _game.Suit.InVacuum && _game.Visor.SleeperIcons()[1].On,
                "no air: no weather, a black sky, the suit on its own oxygen and the visor's vacuum icon lit");
        else Check(surface.Planet.Sky.Density >= SurfaceWeather.NoAir, $"air of its own: its sky's density {surface.Planet.Sky.Density:F2}");
        var seen = surface.Planet.StarSystem;
        Check(seen.Home == moon.Body && seen.Origin == _game.Surface.Planet.StarSystem,
            "its sky is the start world's system seen from the moon: one model, one clock");
        Check(MathF.Abs((float)(surface.Sky.Days - _game.Surface.Sky.Days)) < 1e-6f, $"one clock: the moon's sky and the world's tell the same day ({surface.Sky.Days:F4})");
    }

    IEnumerable<int> StepOut(Celestial moon)
    {
        GD.Print($"-- out onto {moon.Name} --");
        Vessel v = _skiff;
        SurfaceZone surface = _game.Zone;
        if (v.Controller?.Frozen != true) yield break;
        var s = _game.Survivor;
        Vector3 from = default, there = default;
        foreach (int x in _drive.Harness.StepOut(v, 9f, to => (from, there) = (s.WorldFeet, to))) yield return x;
        foreach (int x in _drive.Wait(90)) yield return x;
        Vector3 feet = s.WorldFeet;
        float ground = surface.Grounds.Natural(feet.X, feet.Z);
        Check(s.Seated == null && s.Zone == surface && s.Body.Frame == null && feet.DistanceTo(from) > 4f && MathF.Abs(feet.Y - ground) < 0.4f,
            $"the sleeper got up out of the seat and walked {new Vector2(feet.X - from.X, feet.Z - from.Z).Length():F1} m across the moon's own ground ({feet.DistanceTo(there):F1} m off the spot, feet {feet.Y - ground:F2} m over the ground, standing on {(s.Body.Frame == null ? "the moon" : "a hull")})");
        float slid = 0f, speed = 0f, g = surface.Physics.Zone.Strength;
        foreach (int x in Stride((d, at) => (slid, speed) = (d, at))) yield return x;
        Check(slid < MathF.Max(1f, 2f * _worldStride),
            $"a stride let go stops as on a planet in {g:F1} m/s²: let go at {speed:F1} m/s it carries on {slid:F2} m ({_worldStride:F2} m on the world at {s.Legs.WalkSpeed:F1} m/s)");
        MarkedHere(moon);
        if (moon == _game.Orbit.Moon) foreach (int x in HandsOnMoon(moon)) yield return x;
        foreach (int x in _pilot.Board(v)) yield return x;
        Check(s.Seated == v, "and back into the Skiff's seat");
    }

    float _worldStride;

    /// <summary>
    /// A stride let go: a second and a half's walk away from the Skiff, the key let go with the feet on the ground, and
    /// how far it carries on over it (m), with the speed it was let go at (m/s). (What it flies over a dip counts for nothing: a moon's pull is slow to bring it down.)
    /// </summary>
    IEnumerable<int> Stride(Action<float, float> done)
    {
        var s = _game.Survivor;
        Vector3 feet = s.WorldFeet, away = feet - _skiff.Body.InParentPosition.ToGodot();
        away.Y = 0f;
        Vector3 to = feet + away.Normalized() * 30f;
        _game.Controls.Hold(Key.W);
        for (int i = 0; i < 150 && (i < 90 || !s.Body.OnFloor); i++)
        {
            _drive.Face(new Vector3(to.X, s.WorldEye().Y, to.Z));
            yield return 0;
        }
        _game.Controls.Hold(Key.W, false);
        Vector3 was = s.WorldFeet;
        float slid = 0f, flown = 0f;
        float speed = new Vector2(s.Body.InParentVelocity.X, s.Body.InParentVelocity.Z).Length();
        var trace = new System.Text.StringBuilder();
        for (int i = 0; i < 120; i++)
        {
            yield return 0;
            float step = new Vector2(s.WorldFeet.X - was.X, s.WorldFeet.Z - was.Z).Length();
            was = s.WorldFeet;
            if (s.Body.OnFloor) slid += step;
            else flown += step;
            if (i % 6 == 0) trace.Append($"{(s.Body.OnFloor ? "" : "^")}{new Vector2(s.Body.InParentVelocity.X, s.Body.InParentVelocity.Z).Length():F1} ");
        }
        GD.Print($"  (a stride let go at {speed:F1} m/s carried on {slid:F2} m, and {flown:F2} m through the air; its speed every tenth of a second, ^ off the ground: {trace})");
        done(slid, speed);
    }

    /// <summary>On a moon the visor marks what is the moon's own (its places and deposits found there, the Skiff): none of the start world's.</summary>
    void MarkedHere(Celestial moon)
    {
        Slice.Game.WorldKey on = _game.Worlds.WorldKeyOf(moon.Surface), start = _game.Worlds.WorldKeyOf(_game.Surface);
        Charts charts = _game.SleepersFaction.Charts;
        HashSet<string> own = charts.On(on).Select(m => m.Label.ToUpperInvariant()).ToHashSet();
        List<Visor.Marker> marks = _game.Visor.Markers();
        bool foreign = marks.Any(m => m.Tag == _game.Bunker.Ruin.Name.ToUpperInvariant() || m.Kind is "mark" || m.Kind is "place" or "deposit" && !own.Contains(m.Tag));
        bool skiff = marks.Any(m => m.Kind == "vessel" && m.Tag == _skiff.Name.ToUpperInvariant());
        Check(!foreign && skiff, $"on {moon.Name} the visor marks its own ({string.Join(", ", marks.Select(m => $"{m.Kind} {m.Tag}"))}), none of the start world's (its bunker and {charts.On(start).Count()} finds stay on its chart): {moon.Surface.Planet.Pois.Count} places of its own, {own.Count} finds charted here");
    }

    IEnumerable<int> BackUp()
    {
        GD.Print("-- and back up off it --");
        Vessel v = _skiff;
        int crossings = _game.Spaceflight.Crossings.Count;
        var climb = new ClimbWatch(_game, v);
        foreach (int x in _drive.Harness.Climb(climb.Tick)) yield return x;
        Check(climb.CrossedIn <= ClimbWatch.Within && _game.Spaceflight.Crossings.Count == crossings + 1 && _game.Spaceflight.Here == _game.Orbit.Moon,
            $"the climb off the moon crossed back into orbit within {ClimbWatch.Within:F0} s, the moon still the body below: {climb} ({_game.Spaceflight.Crossings.Count - crossings} crossing(s), the body below {_game.Spaceflight.Here?.Name}; {v.Body.InParentPosition.ToGodot().DistanceTo(_game.Orbit.Moon.Centre):F0} m from {_game.Orbit.Moon.Name}'s centre, its reach {_game.Orbit.Moon.Reach:F0})");
        if (!_game.InOrbit) yield break;
        Check(_game.Spaceflight.Crossings[^1].Audit.Count == 0, "nothing lost or doubled on the way up");
        // On over the band's top and back toward the world, round the moon if it stands between.
        OrbitZone orbit = _game.Orbit;
        Celestial home = orbit.Home, moon = orbit.Moon;
        // Over the world's band on the line to the moon: out of the moon's reach, the world the nearer of the two.
        float over = home.GlobeRadius + home.Ceiling + orbit.Rules.Crossing.Band + 600f;
        Vector3 Back() => home.Centre + (moon.Centre - home.Centre).Normalized() * over;
        foreach (Vector3 way in OrbitTest.RoundTheGlobe(moon, v.Body.InParentPosition.ToGodot(), Back()))
            foreach (int x in _pilot.FlyTo(v, () => way, 300f, 120f, through: true)) yield return x;
        foreach (int x in _pilot.FlyTo(v, Back, 300f, 300f)) yield return x;
        string line = _game.Spaceflight.FlightLine(v);
        Vector3 at = v.Body.InParentPosition.ToGodot();
        Check(_game.Spaceflight.Here == home && line.Contains(Charts.Tidy(home.Body.Name).ToUpperInvariant()),
            $"flown back out of the moon's reach ({at.DistanceTo(moon.Centre) - moon.Reach:F0} m past it, {home.Height(at):F0} m over the world, {moon.Height(at):F0} m over the moon), the world is the body below again and the readout names it: '{line}'");
    }

    /// <summary>
    /// A second moon, the nearest other one you can fly to. The cruise out is skipped (printed): the Skiff is set just
    /// inside its reach, as if it had flown out and waited in its path. Its surface is made as you come near it, its globe
    /// painted from that alike with its far look, it becomes the body below, and the readout names it. A moon farther out is an
    /// orbit world of its own (FarMoonTest), so this finds one only where two moons are near the world.
    /// </summary>
    IEnumerable<int> ToAnotherMoon(Action<Celestial> found)
    {
        GD.Print("-- out to a second moon --");
        OrbitZone orbit = _game.Orbit;
        Vessel v = _skiff;
        Vector3 at = v.Body.InParentPosition.ToGodot();
        // Not a heavy one: a giant's moon can be any size (owner, 22 Nov), and the Skiff can't lift off 2.2 g or more.
        Celestial next = orbit.Moons.Where(c => c != orbit.Moon && !c.Body.Spec.HighGravity).OrderBy(c => at.DistanceTo(c.Centre)).FirstOrDefault();
        if (next == null)
        {
            new Wanted("second moon light enough to fly to").Lacked(_game.World.ToString());
            yield break;
        }
        found(next);
        Vector3 was = next.Centre;
        foreach (int x in _drive.Wait(30)) yield return x;
        float far = at.DistanceTo(next.Centre) - next.GlobeRadius, sweep = next.Centre.DistanceTo(was) * 2f;
        GD.Print($"  ({next.Name} is {far / 1000:F0} km off, going round the turning world at {sweep:F0} m/s; its surface {(next.Surface.Making ? "being made" : "not made yet")})");
        Vector3 inside = next.Centre + (at - next.Centre).Normalized() * (next.Reach - 400f);
        GD.Print($"  (shortcut: the {far / 1000:F0} km cruise out to {next.Name} skipped: the Skiff set {next.Height(inside):F0} m over it, just inside its reach)");
        v.Body.InParentPosition = inside.ToNumerics();
        v.Body.InParentVelocity = N.Vector3.Zero;
        v.Body.InParentAngularVelocity = N.Vector3.Zero;
        v.Binding.Teleport();
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 60 * 300 && !(next.Ready && next.Surface.Arrived && _game.Spaceflight.Here == next); i++) yield return 0;
        Check(_game.Spaceflight.Here == next, $"{next.Name} is the body below");
        Check(next.Ready && next.Surface.Arrived, $"its surface was made off the main thread as you came near and its globe painted from it, in {watch.Elapsed.TotalSeconds:F0} s: {next.Surface.Made?.Spec}");
        if (!next.Ready || _game.Spaceflight.Here != next) yield break;
        PaintedAlike(next, BodySurfaces.Paint(next.Body));
        string line = _game.Spaceflight.FlightLine(v);
        Check(line.Contains(next.Name.ToUpperInvariant()), $"the readout names it: '{line}'");
        var (tx, tz) = next.Map.MapPoint(next.ToGlobe(v.Body.InParentPosition));
        Vector3 Above() => next.ToWorld(next.Map.Direction(tx, tz) * next.RadiusFor(next.Ceiling + orbit.Rules.Crossing.Band + 400f)).ToGodot();
        foreach (int x in _pilot.FlyTo(v, Above, 30f, 400f)) yield return x;
    }
}

/// <summary>
/// The climb into orbit, watched a tick at a time from Space first held: how long it took to cross, and what it climbed
/// on (its climb rate, the thrust up, its mass, the world's pull, the weather's push and the power its thrusters got),
/// so a climb that stalls says why.
/// </summary>
sealed class ClimbWatch
{
    /// <summary>The time a climb gets to the crossing from the ground, s: a craft that can lift off reaches it well inside this.</summary>
    public const float Within = 60f;

    readonly Game.Game _game;
    readonly Vessel _v;
    readonly PhysicsWorld _world;
    readonly float _from;
    int _ticks;
    float _height, _rate, _fastest, _weather, _power = 1f, _top;
    ShipHandling.Handling.HandlingStats _stats;
    readonly System.Text.StringBuilder _trace = new();

    public ClimbWatch(Game.Game game, Vessel v)
    {
        (_game, _v, _world) = (game, v, v.Zone.Physics); // the ground it climbs from
        _from = v.Body.InParentPosition.Y;
    }

    /// <summary>Seconds from Space held to the crossing (infinity: it never crossed).</summary>
    public float CrossedIn { get; private set; } = float.PositiveInfinity;

    /// <summary>Once a tick of the climb; what it climbed on is read on the surface only, up to the crossing.</summary>
    public void Tick()
    {
        if (_game.InOrbit)
        {
            if (float.IsPositiveInfinity(CrossedIn)) CrossedIn = _ticks / 60f;
            return;
        }
        _ticks++;
        Body b = _v.Body;
        (_height, _rate, _stats, _top) = (b.InParentPosition.Y - _from, b.InParentVelocity.Y, _v.Stats, _v.Flight.Top);
        _fastest = MathF.Max(_fastest, _rate);
        _weather = MathF.Max(_weather, b.LastForce(ForceKind.Weather).Length());
        _power = MathF.Min(_power, _v.Flight.Power);
        if (_ticks % 300 == 0) _trace.Append($"{_ticks / 60}s {_height:F0}m@{_rate:F1} ");
    }

    public override string ToString()
    {
        var s = _stats;
        if (s == null) return "no tick of the climb watched";
        float g = _world.Zone.Strength, up = s.Thrust[(int)ShipHandling.Handling.Direction.Up];
        string crossed = float.IsPositiveInfinity(CrossedIn) ? $"not crossed in {_ticks / 60f:F0} s" : $"crossed in {CrossedIn:F1} s";
        return $"{crossed}, {_height:F0} m climbed from {_from:F0} m to the {_world.Zone.Ceiling:F0} m crossing; climbing {_rate:F1} m/s (fastest {_fastest:F1}, cap {_top:F0}); "
               + $"thrust up {up:F0} kN on {s.Mass:F1} t against {g:F2} m/s² (weight {s.Weight:F0} kN, climbs {(up - s.Weight) / s.Mass:F2} m/s²), "
               + $"weather's push at most {_weather / 1000f:F1} kN, power share at least {_power:P0}; {_trace}";
    }
}

/// <summary>
/// As a sleeper out in vacuum does on a long trip (the Skiff's cockpit is open to space): air bottles in the pack (a
/// printed setup shortcut), and one used from it whenever the suit runs low. MoonTest and the moon shots.
/// </summary>
public partial class AirCells : Node
{
    Game.Game _game;

    public static void Give(Game.Game game, int cells = 6)
    {
        game.Pack.Storage.Add("air-cell", cells);
        game.AddChild(new AirCells { _game = game });
        GD.Print($"  (setup: {cells} air bottles for the trip, the Skiff's cockpit being open to space)");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_game.Phase != Phase.Playing || _game.Suit.Dead || _game.Suit.OxygenShare > 0.35) return;
        int slot = _game.Pack.Grid.IndexOf("air-cell");
        if (slot >= 0 && _game.Consume(slot)) GD.Print($"  (an air bottle from the pack: the suit back to {_game.Suit.OxygenShare:P0})");
    }
}
