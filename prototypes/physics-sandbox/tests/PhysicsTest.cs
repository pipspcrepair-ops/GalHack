using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PhysicsSandbox.World;
using ShipHandling.Handling;
using TerrainDigging.Terrain;
using Weather.Forces;
using Weather.Model;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using TInt3 = TerrainDigging.Terrain.Int3;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// Headless tests of the shared physics module, through the integration sandbox. Run with:
///   .\tools\test.ps1 -Project prototypes/physics-sandbox -Scene res://tests/PhysicsTest.tscn
/// (test-all passes --fixed-fps 60 from PhysicsTest.args, so it runs as fast as the machine can.)
///
/// The pure rules are checked first with no engine. Then two identical worlds in their own
/// physics spaces prove determinism, and one sandbox world runs every scenario for real: one
/// physics tick per frame, exactly as in play. Exits 0 if every check passes, 1 if any fails.
/// </summary>
public partial class PhysicsTest : Node
{
    const float Dt = 1f / 60f;

    SandboxWorld _w;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly List<ImpactInfo> _impacts = new();
    readonly List<CraterInfo> _craters = new();
    readonly List<RescueInfo> _rescues = new();
    int _landed;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100; // check after the physics host (-10) and the world's game logic (0)
        GD.Print("-- pure rules --");
        PureChecks();
        _run = Scenarios().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try
        {
            more = _run.MoveNext();
        }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0
            ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)"
            : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenarios()
    {
        if (OS.GetCmdlineUserArgs().Contains("--pure")) yield break; // the pure rules alone
        bool standOnOnly = OS.GetCmdlineUserArgs().Contains("--stand-on"), surfOnly = OS.GetCmdlineUserArgs().Contains("--surf"), stepsOnly = OS.GetCmdlineUserArgs().Contains("--steps");
        if (!standOnOnly && !surfOnly && !stepsOnly && !OS.GetCmdlineUserArgs().Contains("--hulls"))
        {
            GD.Print("-- determinism: two identical worlds, side by side --");
            foreach (int x in Determinism()) yield return x;
        }

        GD.Print("-- the sandbox --");
        // The steps and the shapes need only the ground and a sleeper: not the scene's craft (whose blueprints wait on slice 5's refit).
        _w = new SandboxWorld { Visuals = false, Populate = !standOnOnly && !stepsOnly };
        AddChild(_w);
        if (!_w.Populate) _w.SpawnPlayer(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        _w.Physics.Impact += _impacts.Add;
        _w.Physics.Cratered += _craters.Add;
        _w.Physics.Rescued += _rescues.Add;
        _w.Physics.Landed += _ => _landed++;
        _w.Weather.Calm = true;
        for (int i = 0; i < 5; i++) yield return 0;

        if (OS.GetCmdlineUserArgs().Contains("--perf"))
        {
            foreach (int x in Performance()) yield return x;
            yield break;
        }
        if (OS.GetCmdlineUserArgs().Contains("--hover"))
        {
            GD.Print("-- hover rover: trench, holes, water --");
            foreach (int x in RoverTrench()) yield return x;
            foreach (int x in HoverHoles()) yield return x;
            foreach (int x in HoverOnWater()) yield return x;
            foreach (int x in HoverCushion()) yield return x;
            yield break;
        }
        if (OS.GetCmdlineUserArgs().Contains("--turns"))
        {
            foreach (int x in TurnsWhenStuck()) yield return x;
            yield break;
        }
        if (OS.GetCmdlineUserArgs().Contains("--hulls"))
        {
            GD.Print("-- hulls set into the ground --");
            foreach (int x in HullsInGround()) yield return x;
            yield break;
        }
        if (surfOnly)
        {
            GD.Print("-- Space: jetpack surfing and a held landing --");
            foreach (int x in Surf()) yield return x;
            foreach (int x in Hilltops()) yield return x;
            yield break;
        }
        if (stepsOnly)
        {
            GD.Print("-- stepping down a flight --");
            foreach (int x in StepsDown()) yield return x;
            GD.Print("-- up every way up --");
            foreach (int x in WaysUp()) yield return x;
            GD.Print("-- flights that turn --");
            foreach (int x in TurningFlights()) yield return x;
            GD.Print("-- through every door, open --");
            foreach (int x in DoorsWalked()) yield return x;
            yield break;
        }
        if (standOnOnly)
        {
            GD.Print("-- standing on built shapes --");
            // -- --stand-on --small-base: only the small built base.
            foreach (int x in OS.GetCmdlineUserArgs().Contains("--small-base") ? SmallBase(_w.Catalogue) : StandOnShapes()) yield return x;
            yield break;
        }
        StructureChecks();
        foreach (int x in MultiCellBlocks()) yield return x;
        foreach (int x in ForcePath()) yield return x;
        foreach (int x in NoAutoOrientation()) yield return x;
        foreach (int x in DamageAndCraters()) yield return x;
        foreach (int x in Severing()) yield return x;
        foreach (int x in HullRider()) yield return x;
        foreach (int x in LandingOnMovingHull()) yield return x;
        foreach (int x in CabinRider()) yield return x;
        foreach (int x in SpaceWalk()) yield return x;
        foreach (int x in Airlock()) yield return x;
        foreach (int x in HullWalls()) yield return x;
        foreach (int x in StepsEverywhere()) yield return x;
        foreach (int x in RoverTrench()) yield return x;
        foreach (int x in HoverHoles()) yield return x;
        foreach (int x in GearOnUnevenGround()) yield return x;
        foreach (int x in WindRules()) yield return x;
        foreach (int x in WaterVolume()) yield return x;
        foreach (int x in HoverOnWater()) yield return x;
        foreach (int x in HoverCushion()) yield return x;
        foreach (int x in TornadoFling()) yield return x;
        foreach (int x in StuckSafety()) yield return x;
        foreach (int x in TurnsWhenStuck()) yield return x;
        GD.Print("-- standing on built shapes --");
        foreach (int x in StandOnShapes()) yield return x;
        GD.Print("-- stepping down a flight --");
        foreach (int x in StepsDown()) yield return x;
        GD.Print("-- up every way up --");
        foreach (int x in WaysUp()) yield return x;
        GD.Print("-- flights that turn --");
        foreach (int x in TurningFlights()) yield return x;
        GD.Print("-- through every door, open --");
        foreach (int x in DoorsWalked()) yield return x;
        GD.Print("-- Space: jetpack surfing and a held landing --");
        foreach (int x in Surf()) yield return x;
        foreach (int x in Hilltops()) yield return x;
        GD.Print("-- hulls set into the ground --");
        foreach (int x in HullsInGround()) yield return x;
        foreach (int x in Performance()) yield return x;
    }

    // ==== Pure rules =============================================================================

    void PureChecks()
    {
        var rules = new PhysicsRules();

        // Rotation conventions: a world turn goes on the left, a local turn on the right.
        N.Quaternion pitchUp = MathX.AxisAngle(N.Vector3.UnitX, MathF.PI / 2f);
        N.Quaternion yawLeft = MathX.AxisAngle(N.Vector3.UnitY, MathF.PI / 2f);
        N.Vector3 worldFirst = MathX.Forward(MathX.ThenWorld(pitchUp, yawLeft));
        N.Vector3 localFirst = MathX.Forward(MathX.ThenLocal(yawLeft, pitchUp));
        Check(N.Vector3.Distance(worldFirst, N.Vector3.UnitY) < 1e-5f && N.Vector3.Distance(localFirst, N.Vector3.UnitY) < 1e-5f
              && MathF.Abs(MathX.Heading(yawLeft) - MathF.PI / 2f) < 1e-5f,
            "rotation conventions: world turns compose on the left, local on the right, heading reads the twist about up");

        // The one damage formula, everywhere, never capped.
        bool formula = true;
        float[] masses = { 60f, 100f, 3670f, 8797f, 970_000f };
        float[] speeds = { 0f, 8f, 8.5f, 20f, 70f, 300f, 2000f };
        foreach (float m in masses)
            foreach (float v in speeds)
            {
                float expected = m / 1000f * MathF.Pow(MathF.Max(0f, v - 8f), 2f) * 0.001f;
                formula &= MathF.Abs(Impacts.Damage(m, v, rules.Contacts) - expected) <= 1e-6f * MathF.Max(1f, expected);
            }
        float huge = Impacts.Damage(8797f, 2000f, rules.Contacts);
        float hull = Impacts.Integrity(BodyKind.Vessel, 8797f, rules.Integrity);
        Check(formula && Impacts.Damage(8797f, 8f, rules.Contacts) == 0f && huge > 500f * hull,
            $"impact damage is mass (t) × (speed − 8)² × 0.001 for every mass and speed, zero at 8 m/s and uncapped (2000 m/s does {huge:F0}, {huge / hull:F0}× the hull)");
        Check(MathF.Abs(Impacts.ReducedMass(8797f, 3670f) - 8797f * 3670f / (8797f + 3670f)) < 1e-2f
              && Impacts.ReducedMass(100f, float.PositiveInfinity) == 100f,
            "ramming uses the reduced mass m1·m2/(m1+m2); a fixed obstacle leaves the body's own mass");

        float small = Impacts.CraterRadius(8797f, 30f, rules.Craters), big = Impacts.CraterRadius(970_000f, 60f, rules.Craters);
        float uncapped = 2f * MathF.Cbrt(Impacts.EnergyMJ(970_000f, 60f));
        Check(Impacts.CraterRadius(8797f, 24f, rules.Craters) == 0f && small > 1f && small < 6f && big == 6f && uncapped > 20f
              && Impacts.CraterRadius(60f, 40f, rules.Craters) == 0f,
            $"craters: none below 25 m/s or under 1 m, 2·∛MJ above ({small:F2} m for the Corsair at 30 m/s), capped at the terrain's 6 m (a 970 t ship at 60 m/s would be {uncapped:F0} m)");

        TreeChecks();
        CrashChecks();

        // Integrity is per tonne, and a player lands on their legs: their own safe speed, the same
        // formula. Small hops, jetpack landings and drops up to about 12 m never hurt; only a
        // genuinely high fall does.
        float player = Impacts.Integrity(BodyKind.Player, 100f, rules.Integrity);
        float Fall(float metres) => Impacts.Damage(100f, MathF.Sqrt(2f * 9.8f * metres), rules.Contacts, BodyKind.Player) / player;
        float safe = rules.Contacts.PlayerSafeSpeed, safeDrop = safe * safe / (2f * 9.8f);
        float excess = MathF.Sqrt(2f * 9.8f * 30f) - safe;
        bool sameFormula = MathF.Abs(Impacts.Damage(100f, MathF.Sqrt(2f * 9.8f * 30f), rules.Contacts, BodyKind.Player) - 0.1f * excess * excess * 0.001f) < 1e-7f
                           && Impacts.Damage(8797f, 12f, rules.Contacts, BodyKind.Vessel) == Impacts.Damage(8797f, 12f, rules.Contacts);
        Check(MathF.Abs(hull - 8.797f * 4f) < 1e-4f && Fall(1.5f) == 0f && Fall(12f) == 0f && safeDrop > 11.9f && sameFormula
              && Fall(30f) > 0.08f && Fall(30f) < 0.18f && Fall(50f) > 0.3f && Fall(50f) < 0.5f && Fall(70f) < 1f && Fall(90f) > 1f,
            $"toughness is per tonne (the Corsair has {hull:F1} hull points), and a player lands on their legs: no damage up to {safe:0.#} m/s, " +
            $"a {safeDrop:F1} m drop; a 30 m fall costs {Fall(30f):P0} of their health, 50 m {Fall(50f):P0}, 70 m {Fall(70f):P0}; 90 m kills (the same formula, vessels still safe to {rules.Contacts.SafeSpeed:0.#} m/s)");

        // Greedy boxes cover exactly the solid cells.
        var rng = new Random(7);
        bool covered = true;
        for (int trial = 0; trial < 20; trial++)
        {
            var solid = new bool[16 * 16 * 16];
            for (int i = 0; i < solid.Length; i++) solid[i] = rng.NextDouble() < (trial % 2 == 0 ? 0.3 : 0.85);
            var boxes = StructureCollision.MergeBoxes(solid);
            var hit = new int[solid.Length];
            foreach (var (x0, y0, z0, x1, y1, z1) in boxes)
                for (int z = z0; z < z1; z++)
                    for (int y = y0; y < y1; y++)
                        for (int x = x0; x < x1; x++)
                            hit[x + 16 * (y + 16 * z)]++;
            for (int i = 0; i < solid.Length; i++) covered &= hit[i] == (solid[i] ? 1 : 0);
        }
        Check(covered, "the greedy box merge covers every solid cell exactly once and no empty one (20 random chunks)");

        // Riding conversions round-trip.
        var ship = new Body { Mass = 1000f, InParentPosition = new N.Vector3(5, 50, -3), InParentRotation = MathX.AxisAngle(N.Vector3.Normalize(new N.Vector3(1, 2, 3)), 0.7f),
            InParentVelocity = new N.Vector3(20, -3, 4), InParentAngularVelocity = new N.Vector3(0.2f, 0.5f, -0.3f) };
        var rider = new Body { Mass = 100f, InParentPosition = new N.Vector3(6, 52, -1), InParentVelocity = new N.Vector3(1, 2, 3) };
        rider.InParentRotation = MathX.AxisAngle(N.Vector3.Normalize(new N.Vector3(-2, 1, 1)), 0.4f);
        N.Vector3 p0 = rider.WorldPosition, v0 = rider.WorldVelocity;
        N.Quaternion q0 = rider.WorldRotation;
        Riding.EnterCabin(rider, ship);
        N.Vector3 p1 = rider.WorldPosition, v1 = rider.WorldVelocity;
        N.Quaternion q1 = rider.WorldRotation;
        Riding.LeaveCabin(rider);
        Check(N.Vector3.Distance(p0, p1) < 1e-4f && N.Vector3.Distance(v0, v1) < 1e-4f && N.Vector3.Distance(v0, rider.InParentVelocity) < 1e-4f
              && MathF.Abs(N.Quaternion.Dot(q0, q1)) > 0.99999f && MathF.Abs(N.Quaternion.Dot(q0, rider.InParentRotation)) > 0.99999f,
            "joining a ship's cabin world and letting go both keep world position, velocity (spin included) and orientation");

        // Letting go: a jump at once; out of contact only after the grace time; never inside.
        var riding = new PhysicsRules.RidingData();
        Riding.EnterCabin(rider, ship);
        rider.OnOuterHull = true;
        bool held = true;
        for (float t = 0f; t < riding.LetGoAfter - 0.05f; t += 1f / 60f) held &= !Riding.LetGo(riding, rider, false, false, 0.3f, 1f / 60f);
        bool touchedAgain = !Riding.LetGo(riding, rider, false, true, 0.1f, 1f / 60f) && Riding.OutOfContactFor(rider) == 0f;
        bool lost = false;
        for (float t = 0f; t < riding.LetGoAfter + 0.05f; t += 1f / 60f) lost |= Riding.LetGo(riding, rider, false, false, riding.LetGoNear + 0.1f, 1f / 60f);
        bool far = Riding.LetGo(riding, rider, false, true, riding.LetGoDistance + 0.1f, 1f / 60f);
        bool jump = Riding.LetGo(riding, rider, true, true, 0f, 1f / 60f);
        rider.OnOuterHull = false;
        bool inside = !Riding.LetGo(riding, rider, true, false, 9f, 10f);
        Check(held && touchedAgain && lost && far && jump && inside,
            $"letting go of a hull: a jump at once, {riding.LetGoAfter:0.0#} s out of contact more than {riding.LetGoNear:0.0#} m off it, or {riding.LetGoDistance:0.0#} m off it, never from inside");

        // Turning a walk frame onto a new up keeps the heading as near as it can.
        var walker = new Body { InParentRotation = MathX.Yaw(0.6f) };
        N.Vector3 forward = MathX.Forward(walker.InParentRotation);
        Riding.SetUp(walker, N.Vector3.UnitZ);
        N.Vector3 turnedUp = MathX.Rotate(walker.InParentRotation, N.Vector3.UnitY), turnedForward = MathX.Forward(walker.InParentRotation);
        N.Vector3 carried = N.Vector3.Normalize(MathX.Rotate(Riding.FromTo(N.Vector3.UnitY, N.Vector3.UnitZ), forward));
        Check(N.Vector3.Distance(turnedUp, N.Vector3.UnitZ) < 1e-4f && N.Vector3.Distance(walker.InParentUp, N.Vector3.UnitZ) < 1e-4f
              && N.Vector3.Distance(turnedForward, carried) < 1e-3f,
            "turning onto a new up (a hull face) turns the walk frame by the smallest rotation, so forward stays forward");
    }

    void StructureChecks()
    {
        foreach (Ship s in new[] { _w.Corsair, _w.Rover })
        {
            StructureStats st = StructureStats.Compute(s.Structure);
            HandlingStats h = HandlingModel.Compute(s.Spec, new FlightConditions(9.8f, true), _w.Handling);
            bool massAgrees = MathF.Abs(s.Body.Mass - (float)st.Mass * 1000f) < 0.05f && MathF.Abs(h.Mass - (float)st.Mass) < 1e-4f;
            bool thrustAgrees = true;
            // Building's thrust per direction is the handling model's thrust per direction.
            (Direction d, Dir dir)[] map =
            {
                (Direction.Forward, Dir.NegZ), (Direction.Back, Dir.PosZ), (Direction.Up, Dir.PosY),
                (Direction.Down, Dir.NegY), (Direction.Left, Dir.NegX), (Direction.Right, Dir.PosX),
            };
            foreach (var (d, dir) in map) thrustAgrees &= MathF.Abs(h.Thrust[(int)d] - (float)st.Thrust[(int)dir]) < 1e-3f;
            Check(massAgrees && thrustAgrees,
                $"{s.Structure.Name} from its blueprint: body mass {s.Body.Mass:F0} kg = the blocks' {st.Mass:F3} t = the handling model's; " +
                $"thrust per direction is building's (fwd {h.Accel(Direction.Forward):F1} m/s², up {h.Accel(Direction.Up):F1}, turn {h.TurnRate:F0}°/s, lift {h.LiftMargin:+0;-0} kN)");
        }
        Ship c = _w.Corsair;
        Check(c.HullShapes.ShapeCount > 0 && c.HullShapes.ShapeCount < c.Structure.Count / 3 && c.Interior.Count > 100, // the Shuttle's cabin, 4 x 3 x 11 m less its chairs and lockers
            $"the Corsair is one body of {c.HullShapes.ShapeCount} collider shapes for {c.Structure.Count} blocks, with {c.Interior.Count} interior cells to walk in");

        // One block edited: only its chunk's colliders are rebuilt (hull and cabin), never the whole body.
        Ship scratch = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(90f, 150f, 90f), 0f, landed: false);
        int chunks = scratch.Structure.Chunks.Count, shapesBefore = scratch.HullShapes.ShapeCount;
        // On the roof: the cell over the highest block amidships (a cell already taken would be refused and edit nothing).
        int roof = scratch.Structure.Bounds().max.Y;
        while (!scratch.Structure.TryGet(new SInt3(0, roof, 0), out _)) roof--;
        var cell = new SInt3(0, roof + 1, 0);
        PlaceError placed = Building.Place(scratch.Structure, cell, Building.Make(scratch.Structure, scratch.Structure.Catalogue.Type("iron-plated")), Claim.None);
        var watch = Stopwatch.StartNew();
        scratch.ApplyEdits();
        double ms = watch.Elapsed.TotalMilliseconds;
        Check(placed == PlaceError.None && scratch.HullShapes.LastRebuilt == 1 && chunks >= 4 && scratch.HullShapes.ShapeCount >= shapesBefore,
            $"collider strategy: placing one block ({placed}) rebuilds the shapes of {scratch.HullShapes.LastRebuilt} of the structure's {chunks} chunks " +
            $"(hull and cabin together, mass and centre of mass refreshed) in {ms:F2} ms; the other chunks keep their shapes");
        _w.Remove(scratch);
    }

    // ==== Determinism ===========================================================================

    IEnumerable<int> Determinism()
    {
        var views = new SubViewport[2];
        var worlds = new SandboxWorld[2];
        for (int i = 0; i < 2; i++)
        {
            views[i] = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(2, 2) };
            AddChild(views[i]);
            worlds[i] = new SandboxWorld { Visuals = false };
            views[i].AddChild(worlds[i]);
            worlds[i].Weather.Sim.Snap(WeatherKind.DustStorm);
        }
        for (int i = 0; i < 3; i++) yield return 0;
        if (worlds.Any(w => w.Corsair == null || w.Rover == null))
        {
            Check(false, "both determinism worlds spawn the Corsair and the rover (a blueprint failed to load: see the error above)");
            foreach (SubViewport v in views) v.QueueFree();
            yield break;
        }

        double worst = 0;
        int ticks = 420, compared = 0;
        int craters = 0;
        worlds[0].Physics.Cratered += _ => craters++;
        for (int t = 0; t < ticks; t++)
        {
            foreach (SandboxWorld w in worlds) Script(w, t);
            yield return 0;
            IReadOnlyList<Body> a = worlds[0].Physics.Bodies, b = worlds[1].Physics.Bodies;
            if (a.Count != b.Count)
            {
                worst = double.PositiveInfinity;
                break;
            }
            for (int i = 0; i < a.Count; i++)
            {
                worst = Math.Max(worst, N.Vector3.Distance(a[i].InParentPosition, b[i].InParentPosition));
                worst = Math.Max(worst, N.Vector3.Distance(a[i].InParentVelocity, b[i].InParentVelocity));
                worst = Math.Max(worst, (a[i].InParentRotation - b[i].InParentRotation).Length());
                compared++;
            }
        }
        bool sameTerrain = worlds[0].Store.EditStateHash() == worlds[1].Store.EditStateHash();
        float corsairTravel = N.Vector3.Distance(worlds[0].Corsair.Body.InParentPosition, new N.Vector3(0, 24, 0));
        Check(worst == 0 && sameTerrain && craters > 0 && corsairTravel > 50f,
            $"the same inputs give identical trajectories: two worlds in their own physics spaces, 7 s of a dust storm, " +
            $"the Corsair flown and crashed ({craters} crater), the rover driven, crates flung by a tornado: " +
            $"{compared} body-ticks compared, max difference {worst} (positions, velocities, rotations), terrain edits identical");
        foreach (SubViewport v in views) v.QueueFree();
        yield return 0;
    }

    /// <summary>The scripted inputs both determinism worlds get, tick for tick.</summary>
    static void Script(SandboxWorld w, int t)
    {
        Ship c = w.Corsair, r = w.Rover;
        float s = t * Dt;
        if (t < 240) c.Flight.Input = PilotInput.Hands(new Vector3(0.4f * Mathf.Sin(s), t < 60 ? 1f : 0.2f, -0.5f), new Vector3(0.1f, 0.5f * Mathf.Sin(s * 0.7f), 0f), boost: t == 90);
        else c.Flight.Input = PilotInput.Autopilot;
        if (t == 240) c.Body.InParentVelocity = new N.Vector3(4f, -60f, 0f); // thrown at the ground: a crash, a crater
        r.Flight.Input = PilotInput.Hands(new Vector3(0.2f * Mathf.Sin(s * 2f), 0f, -0.8f), new Vector3(0f, 0.25f * Mathf.Sin(s), 0f));
        r.Flight.Input.Jump = t == 150;
        if (t == 60)
        {
            Tornado tornado = w.Weather.Sim.SpawnTornado(new Vector3(14f, 0f, 9f), new Vector3(14f, 0f, 20f));
            tornado.SkipFormation();
        }
    }

    // ==== The one force path ======================================================================

    sealed class TestPush : IForceProvider
    {
        public readonly Dictionary<Body, N.Vector3> Forces = new();

        public void ApplyForces(PhysicsWorld world, float dt)
        {
            foreach (var (b, f) in Forces) world.AddForce(b, f, ForceKind.Other);
        }
    }

    IEnumerable<int> ForcePath()
    {
        _w.Weather.Calm = false;
        _w.Weather.Sim.Snap(WeatherKind.DustStorm);
        Ship vessel = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(0, 140, -40), 0f, landed: false);
        Ship wreck = _w.SpawnVessel(SandboxWorld.HoverRover, new N.Vector3(25, 140, -40), 0f, landed: false);
        _w.Physics.MakeWreck(wreck.Body);
        Crate crate = Crate.Spawn(_w, new N.Vector3(-20, 140, -40), 0);
        Creature creature = Creature.Spawn(_w, new N.Vector3(-35, 140, -40));
        _w.Player.PlaceOutside(new N.Vector3(40, 140, -40));
        vessel.Flight.Input = PilotInput.Hands(new Vector3(0.5f, 0.3f, -1f), new Vector3(0f, 0.4f, 0f));
        var push = new TestPush();
        var probe = new N.Vector3(600f, 0f, 0f);
        foreach (Body b in new[] { vessel.Body, wreck.Body, crate.Body, creature.Body, _w.Player.Body }) push.Forces[b] = probe;
        _w.Physics.ForceProviders.Add(push);
        for (int i = 0; i < 3; i++) yield return 0;

        var bodies = new (string name, Body body)[]
        {
            ("vessel", vessel.Body), ("wreck", wreck.Body), ("crate", crate.Body), ("creature", creature.Body), ("player", _w.Player.Body),
        };
        var worst = new double[bodies.Length];
        var last = new (N.Vector3 v, N.Vector3 f, N.Vector3 j)[bodies.Length];
        for (int i = 0; i < bodies.Length; i++) last[i] = (Tracked(bodies[i].body), bodies[i].body.LastTotalForce, bodies[i].body.LastImpulse);
        for (int t = 0; t < 40; t++)
        {
            yield return 0;
            for (int i = 0; i < bodies.Length; i++)
            {
                Body b = bodies[i].body;
                N.Vector3 v = Tracked(b);
                // Kinematic bodies are integrated in this tick; free bodies by the engine's step
                // that followed the last tick, from that tick's sums.
                var (pv, pf, pj) = last[i];
                N.Vector3 f = b.Motion == GalHack.Physics.Motion.Kinematic ? b.LastTotalForce : pf;
                N.Vector3 j = b.Motion == GalHack.Physics.Motion.Kinematic ? b.LastImpulse : pj;
                N.Vector3 expected = pv + f / b.Mass * Dt + j / b.Mass;
                worst[i] = Math.Max(worst[i], N.Vector3.Distance(v, expected) / Math.Max(1.0, expected.Length()));
                last[i] = (v, b.LastTotalForce, b.LastImpulse);
            }
        }
        string detail = string.Join(", ", bodies.Select((x, i) =>
            $"{x.name} {x.body.Mass:F0} kg: {probe.X / x.body.Mass:F3} m/s² from the 600 N probe (error {worst[i]:E1})"));
        Check(worst.All(e => e < 1e-4), $"every body type accelerates at ΣF/m through the one force path (gravity, weather, thrust, legs, a probe): {detail}");
        N.Vector3 weather = crate.Body.LastForce(ForceKind.Weather), thrust = vessel.Body.LastForce(ForceKind.Thrust);
        Check(weather.Length() > 1f && thrust.Length() > vessel.Body.Mass * 9f && crate.Body.LastForce(ForceKind.Gravity).Y < -crate.Body.Mass * 9.7f,
            $"and the sums really hold all the sources: dust-storm wind on the crate {weather.Length():F0} N, the Corsair's thrust {thrust.Length() / 1000f:F1} kN, gravity {crate.Body.LastForce(ForceKind.Gravity).Y:F0} N");

        _w.Physics.ForceProviders.Remove(push);
        _w.Remove(vessel);
        _w.Remove(wreck);
        _w.Remove(crate);
        _w.Remove(creature);
        _w.Weather.Calm = true;
        _w.Player.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        yield return 0;
    }

    /// <summary>
    /// A flying vessel never orients itself: left banked or pitched, hands off or on the autopilot,
    /// in air or in space, it keeps that attitude. Flown through the whole shared flight path (the
    /// handling model, the vessel controller, thrust against gravity), all six at once.
    /// </summary>
    IEnumerable<int> NoAutoOrientation()
    {
        var attitudes = new (string name, N.Quaternion turn)[]
        {
            ("40° of bank", MathX.AxisAngle(N.Vector3.UnitZ, Units.Radians(40f))),
            ("30° nose up", MathX.AxisAngle(N.Vector3.UnitX, Units.Radians(30f))),
            ("25° nose down and 60° of bank", N.Quaternion.Normalize(MathX.AxisAngle(N.Vector3.UnitX, Units.Radians(-25f)) * MathX.AxisAngle(N.Vector3.UnitZ, Units.Radians(60f)))),
        };
        var flown = new List<(string what, Ship ship, N.Quaternion start)>();
        for (int i = 0; i < attitudes.Length * 2; i++)
        {
            bool space = i % 2 == 1;
            var (name, turn) = attitudes[i / 2];
            float altitude = space ? _w.Physics.Zone.Ceiling + 150f : 160f;
            Ship ship = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(-60f + i * 24f, altitude, -70f), 0f, landed: false);
            ship.Body.InParentRotation = MathX.ThenLocal(ship.Body.InParentRotation, turn);
            ship.Body.InParentVelocity = MathX.Forward(ship.Body.InParentRotation) * 20f; // flying on at 20 m/s
            ship.Binding.Teleport();
            // Half of them with hands off the stick, half with nobody in the seat (the autopilot holds course).
            ship.Flight.Input = i / 2 % 2 == 0 ? PilotInput.LetGo : PilotInput.Autopilot;
            flown.Add(($"{name} in {(space ? "space" : "air")}, {(ship.Flight.Input.Seated ? "hands off" : "autopilot")}", ship, ship.Body.InParentRotation));
        }
        float worst = 0f;
        string worstWhat = "";
        for (int t = 0; t < 600; t++)
        {
            yield return 0;
            foreach (var (what, ship, start) in flown)
            {
                float off = AngleBetween(ship.Body.InParentRotation, start);
                if (off < worst) continue;
                worst = off;
                worstWhat = what;
            }
        }
        bool flying = flown.All(f => !f.ship.Vessel.Frozen && !f.ship.IsWreck);
        Check(flying && worst < 0.01f,
            $"no auto-orientation through the shared flight path: six Corsairs left banked or pitched (40° of bank, 30° nose up, 25° down and 60° banked), " +
            $"in air and in space, hands off or on the autopilot, keep that attitude for 10 s: worst drift {worst:F4}° ({worstWhat})");
        foreach (var (_, ship, _) in flown) _w.Remove(ship);
        yield return 0;
    }

    /// <summary>
    /// The angle between two orientations, degrees, from the sine of the half angle (an arccosine of
    /// their dot product can't resolve hundredths of a degree in single precision).
    /// </summary>
    static float AngleBetween(N.Quaternion a, N.Quaternion b)
    {
        N.Quaternion d = N.Quaternion.Normalize(a * N.Quaternion.Conjugate(b));
        float sinHalf = MathF.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
        return Units.Degrees(2f * MathF.Asin(MathF.Min(1f, sinHalf)));
    }

    /// <summary>The velocity each integrator integrates: a kinematic body's origin, a free body's centre of mass.</summary>
    static N.Vector3 Tracked(Body b) => b.Motion == GalHack.Physics.Motion.Kinematic ? b.InParentVelocity : b.InParentPointVelocity(b.InParentCenterOfMass);

    // ==== Damage and craters =====================================================================

    IEnumerable<int> DamageAndCraters()
    {
        // A hard landing on the hull, gear still up: the formula exactly, from the body's own mass.
        N.Vector3 spot = _w.Ground(-55f, -12f);
        Ship drop = _w.SpawnVessel(SandboxWorld.Shuttle, spot + new N.Vector3(0, 9f, 0), 0.4f, landed: false);
        drop.Body.InParentVelocity = new N.Vector3(0f, -23f, 0f);
        _impacts.Clear();
        for (int i = 0; i < 60 && !_impacts.Any(x => x.Body == drop.Body); i++) yield return 0;
        ImpactInfo hit = _impacts.FirstOrDefault(x => x.Body == drop.Body);
        float expected = hit == null ? -1f : Impacts.Damage(drop.Body.Mass, hit.Speed, _w.Rules.Contacts);
        Check(hit != null && hit.HitGround && MathF.Abs(hit.Damage - expected) < 1e-5f && MathF.Abs(drop.Body.Damage - SumDamage(drop.Body)) < 1e-5f && hit.Speed > 15f,
            $"a {hit?.Speed:F1} m/s belly landing does {hit?.Damage:F2} damage = {drop.Body.Mass / 1000f:F2} t × ({hit?.Speed:F1} − 8)² × 0.001, and the hull counts exactly that ({drop.Body.Damage / drop.Body.Integrity:P0} of it)");
        _w.Remove(drop);

        // A dive far past what the hull can take: damage is never capped, and the ground cratered.
        spot = _w.Ground(-60f, 30f);
        float before = spot.Y;
        int craterCount = _craters.Count;
        Ship dive = _w.SpawnVessel(SandboxWorld.Shuttle, spot + new N.Vector3(0, 40f, 0), 0f, landed: false);
        dive.Body.InParentVelocity = new N.Vector3(0f, -100f, 0f);
        // The flight model holds it to the air speed (about one hull's worth of damage at the ground), so it comes down
        // already 60% gone: the dive does far more than it has left, and every bit of it counts.
        float worn = _w.Physics.Hurt(dive.Body, 0.6f * dive.Body.Integrity);
        int logBefore = _w.Terrain.Log.CellCount;
        _impacts.Clear();
        for (int i = 0; i < 60 && _craters.Count == craterCount; i++) yield return 0;
        hit = _impacts.FirstOrDefault(x => x.Body == dive.Body && x.HitGround);
        CraterInfo crater = _craters.Count > craterCount ? _craters[^1] : null;
        float formula = hit == null ? 0f : Impacts.Damage(dive.Body.Mass, hit.Speed, _w.Rules.Contacts);
        float uncappedRadius = hit == null ? 0f : 2f * MathF.Cbrt(Impacts.EnergyMJ(dive.Body.Mass, hit.Speed));
        Check(hit != null && MathF.Abs(hit.Damage - formula) < 1e-4f && hit.Damage > 2f * (dive.Body.Integrity - worn)
              && dive.Body.Damage >= worn + formula - 1e-3f && dive.Body.Damage > 1.5f * dive.Body.Integrity,
            $"a {hit?.Speed:F0} m/s dive on a hull {worn / dive.Body.Integrity:P0} gone does {hit?.Damage:F1} damage, {hit?.Damage / (dive.Body.Integrity - worn):F1}× what it had left, " +
            $"and the hull counts all of it ({dive.Body.Damage / dive.Body.Integrity:F1}× the hull): never capped at what it had left");

        bool logged = crater != null;
        int inLog = 0, inStore = 0;
        if (crater != null)
        {
            EditLog edits = _w.Store.ExportEdits();
            var c = TInt3.Floor(crater.Center);
            int r = (int)MathF.Ceiling(crater.Radius) + 1;
            for (int y = -r; y <= r; y++)
                for (int z = -r; z <= r; z++)
                    for (int x = -r; x <= r; x++)
                    {
                        var cell = new TInt3(c.X + x, c.Y + y, c.Z + z);
                        if (!_w.Store.IsRemoved(cell)) continue;
                        inStore++;
                        if (edits.Contains(cell) && _w.Terrain.Log.Contains(cell)) inLog++;
                    }
            logged = inLog == inStore && inStore >= crater.CellsRemoved && _w.Terrain.Log.CellCount - logBefore == crater.CellsRemoved;
        }
        Check(crater != null && crater.Radius <= _w.Rules.Craters.MaxRadius && crater.Radius <= ChunkStore.MaxCraterRadius
              && crater.CellsRemoved > 100 && crater.CellsRemoved <= ChunkStore.MaxCraterCells && logged && uncappedRadius > crater.Radius,
            $"it cut a real crater through the terrain's edit API: {crater?.CellsRemoved} cells (cap {ChunkStore.MaxCraterCells}), radius {crater?.Radius:F1} m " +
            $"(the formula says {uncappedRadius:F1}, capped at {ChunkStore.MaxCraterRadius:F0}), every cell in the store's export and the session's edit log");

        for (int i = 0; i < 90; i++) yield return 0;
        // Measured where it struck: the hull's lowest point, not its centre over the spot, makes the hole.
        N.Vector3 struck = crater?.Center ?? spot;
        before = _w.Ground(struck.X, struck.Z).Y;
        float floor = _w.GroundTop(struck.X, struck.Z);
        Check(dive.IsWreck && dive.Body.Motion == GalHack.Physics.Motion.Free && floor < before - 2f && !_w.Physics.Stuck.IsStuck(dive.Body, out _),
            $"with no hull points left it lost power and became a free wreck, now lying in its own hole (ground {before - floor:F1} m lower than before)");
        _w.Remove(dive);

        // Ramming: both sides take the same damage, from the reduced mass. (A hover rover would
        // hop over the parked ship: its look-ahead sees the hull as a rock to lift over.)
        Ship parked = _w.Corsair;
        Ship rammer = _w.SpawnVessel(SandboxWorld.Shuttle, parked.Body.InParentPosition + new N.Vector3(-22f, 0.3f, 0f), -MathF.PI / 2f, landed: false);
        rammer.Body.InParentVelocity = new N.Vector3(20f, 0f, 0f); // unmanned: the autopilot holds course
        long parkedTicks = parked.Vessel.SimulatedTicks;
        float rammerBefore = rammer.Body.Damage, parkedBefore = parked.Body.Damage;
        _impacts.Clear();
        for (int i = 0; i < 90 && !_impacts.Any(x => x.Other != null); i++) yield return 0;
        ImpactInfo ram = _impacts.FirstOrDefault(x => x.Other != null);
        float mu = Impacts.ReducedMass(rammer.Body.Mass, parked.Body.Mass);
        float rammerTook = rammer.Body.Damage - rammerBefore, parkedTook = parked.Body.Damage - parkedBefore;
        Check(ram != null && MathF.Abs(ram.Damage - Impacts.Damage(mu, ram.Speed, _w.Rules.Contacts)) < 1e-5f
              && MathF.Abs(rammerTook - parkedTook) < 1e-5f && rammerTook > 0f,
            $"a Corsair rams the parked one at {ram?.Speed:F1} m/s: both take {rammerTook:F3} damage, from the reduced mass {mu:F0} kg");
        for (int i = 0; i < 30; i++) yield return 0;
        Check(parked.Vessel.SimulatedTicks > parkedTicks, $"and the rammed Corsair was knocked loose ({parked.Body.InParentVelocity.Length():F1} m/s)");
        _w.Remove(rammer);
        for (int i = 0; i < 120; i++) yield return 0;

        // Falls: the player is hurt by the same formula (with their own safe speed), with no floor
        // at all. A 10 m drop lands them unhurt; 30 m costs a little.
        Player p = _w.Player;
        var drops = new List<(float metres, float speed, float lost)>();
        foreach (float metres in new[] { 10f, 30f })
        {
            p.Health.Set(p.Health.Max);
            p.PlaceOutside(_w.Ground(-40f, -25f) + N.Vector3.UnitY * metres);
            float healthBefore = p.Health.Current;
            float fastest = 0f;
            _impacts.Clear();
            for (int i = 0; i < 200 && !(p.Body.OnFloor && fastest > 1f); i++)
            {
                yield return 0;
                if (!p.Body.OnFloor) fastest = MathF.Max(fastest, -p.Body.InParentVelocity.Y);
            }
            hit = _impacts.LastOrDefault(x => x.Body == p.Body);
            float lost = healthBefore - p.Health.Current;
            bool byFormula = MathF.Abs(lost - Impacts.Damage(100f, hit?.Speed ?? fastest, _w.Rules.Contacts, BodyKind.Player)) < 1e-6f;
            drops.Add((metres, fastest, byFormula ? lost / p.Health.Max : float.NaN));
        }
        Check(drops[0].lost == 0f && drops[0].speed > 12f && drops[1].lost > 0.02f && drops[1].lost < 0.2f,
            $"a 10 m drop lands the player at {drops[0].speed:F1} m/s unhurt; a 30 m fall at {drops[1].speed:F1} m/s costs {drops[1].lost:P0} of their health: " +
            $"the same formula with their own {_w.Rules.Contacts.PlayerSafeSpeed:0.#} m/s safe speed, no floor");
        p.Health.Set(p.Health.Max);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        yield return 0;
    }

    float SumDamage(Body b) => _impacts.Where(x => x.Body == b || x.Other == b).Sum(x => x.Damage);

    // ==== Severing ==============================================================================

    IEnumerable<int> Severing()
    {
        Ship ship = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(-20f, 95f, 30f), 0.3f, landed: false);
        ship.Body.InParentVelocity = new N.Vector3(6f, 3f, -25f);
        for (int i = 0; i < 30; i++)
        {
            ship.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.6f, new Vector3(0.2f, 0.7f, 0.3f)); // turning hard: plenty of spin
            yield return 0;
        }
        N.Vector3 p0 = Ship.BlockMomentum(ship.Structure, ship.Body, out float m0);
        float spin = ship.Body.InParentAngularVelocity.Length();
        var (destroyed, wrecks) = ship.ShootThrough(Ship.PortPodMount);

        N.Vector3 p1 = Ship.BlockMomentum(ship.Structure, ship.Body, out float m1);
        foreach (Ship w in wrecks)
        {
            m1 += w.Body.Mass;
            p1 += w.Body.InParentMomentum;
        }
        foreach (var (pos, block) in destroyed)
        {
            float bm = Units.Kilograms(ship.Structure.Catalogue.StatsFor(block).Mass);
            m1 += bm;
            p1 += bm * ship.Body.InParentPointVelocity(ship.Body.InParentPoint(StructureBridge.CellCenter(ship.Structure, pos)));
        }
        Ship pod = wrecks.FirstOrDefault();
        MassProperties podMass = pod == null ? default : StructureBridge.Mass(pod.Structure);
        Check(wrecks.Count == 1 && pod.Body.Kind == BodyKind.Wreck && pod.Body.Motion == GalHack.Physics.Motion.Free
              && MathF.Abs(m0 - m1) < 0.01f && N.Vector3.Distance(p0, p1) < 1e-4f * p0.Length() && MathF.Abs(pod.Body.Mass - podMass.Mass) < 0.01f
              && MathF.Abs(ship.Body.Mass - StructureBridge.Mass(ship.Structure).Mass) < 0.01f,
            $"shooting through the pod's mounting severs it into a free wreck ({pod?.Structure.Count} blocks, {pod?.Body.Mass:F0} kg) " +
            $"while the ship turns at {spin:F2} rad/s: total mass {m0:F1} → {m1:F1} kg and momentum {p0.Length():F1} → {p1.Length():F1} kg·m/s " +
            $"(difference {N.Vector3.Distance(p0, p1):E1}) with the {destroyed.Count} shot-out blocks counted");

        // Two frames on, the engine has stepped the wreck once (its step follows each tick): its
        // velocity is the inherited one plus exactly that tick's forces (gravity and air drag) over its mass.
        N.Vector3 expected = pod == null ? default : pod.Body.InParentPointVelocity(pod.Body.InParentCenterOfMass);
        yield return 0;
        N.Vector3 pushed = pod == null ? default : pod.Body.LastTotalForce / pod.Body.Mass * Dt;
        yield return 0;
        var rigid = (pod?.Binding as FreeBinding)?.Rigid;
        N.Vector3 actual = rigid?.LinearVelocity.ToNumerics() ?? default;
        N.Vector3 drift = actual - expected;
        Check(rigid != null && N.Vector3.Distance(drift, pushed) < 1e-3f,
            $"the engine's wreck body carries on with the momentum it inherited ({expected.Length():F1} m/s at its centre of mass): one engine step later it has changed by exactly gravity and drag over its mass ({drift.Length():F3} m/s, off by {N.Vector3.Distance(drift, pushed):E1})");

        // The second pod, shot with a blast behind it: thrown clear and tumbling.
        var (_, more) = ship.ShootThrough(Ship.StarboardPodMount, push: 6f);
        float tumble = 0f;
        for (int i = 0; i < 45; i++)
        {
            yield return 0;
            if (more.Count > 0) tumble = MathF.Max(tumble, (more[0].Binding as FreeBinding).Rigid.AngularVelocity.Length());
        }
        Check(more.Count == 1 && tumble > spin + 0.3f && ship.Stats.Accel(Direction.Forward) < 1f,
            $"the other pod, blasted off, tumbles away at up to {tumble:F1} rad/s; the ship's numbers follow its blocks (forward accel now {ship.Stats.Accel(Direction.Forward):F1} m/s²: both main engines gone)");
        foreach (Ship w in wrecks.Concat(more)) _w.Remove(w);
        _w.Remove(ship);
        yield return 0;
    }

    // ==== Riding: one mechanism, the cabin world, inside and out on the hull =====================

    /// <summary>Spots on the Shuttle, in its own frame: on its roof over its middle (clear of the down jet), at the roof's starboard edge, behind its hatch on the step.</summary>
    static readonly N.Vector3 OnRoof = new(0.5f, 3.53f, 0.5f), RoofEdge = new(1.5f, 3.53f, -3f), OnStep = new(-0.5f, -0.47f, 6.9f);

    /// <summary>
    /// Where a person stands aboard nearest a point in a structure's own frame: on top of a block with room over it for their
    /// height, read off the structure as it is built, so a block grown or moved never stands them inside it.
    /// </summary>
    static N.Vector3 StandNear(Structure s, N.Vector3 wanted)
    {
        float cell = s.Grid.CellSize;
        int room = (int)MathF.Ceiling(Player.Height / cell);
        N.Vector3 best = wanted;
        float nearest = float.PositiveInfinity;
        foreach (var (c, _) in s.Cells())
        {
            bool clear = true;
            for (int k = 1; k <= room && clear; k++) clear = !s.Has(c + SInt3.UnitY * k);
            N.Vector3 feet = StructureBridge.CellCenter(s, c) + N.Vector3.UnitY * (cell * 0.5f);
            float d = N.Vector3.Distance(feet, wanted);
            if (clear && d < nearest) (best, nearest) = (feet, d);
        }
        return best;
    }

    IEnumerable<int> HullRider()
    {
        Ship ship = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(0f, 70f, -30f), 0f, landed: false);
        ship.Flight.Input = PilotInput.LetGo;
        Player p = _w.Player;
        p.Yaw = 0f;
        p.Pitch = 0f;
        N.Vector3 standLocal = OnRoof + N.Vector3.UnitY * 0.07f; // just over the roof, clear of the down jet
        p.PlaceOutside(ship.Body.InParentPoint(standLocal));
        for (int i = 0; i < 30; i++) yield return 0;
        bool joined = p.OnHull == ship && p.Body.OnFloor && p.Node.GetParent() == ship.Cabin;
        N.Vector3 startLocal = p.Body.InParentPosition;
        float worst = 0f, maxSpeed = 0f, turned = 0f;
        float startHeading = MathX.Heading(ship.Body.InParentRotation);
        bool stayed = true;
        for (int t = 0; t < 600; t++)
        {
            float s = t * Dt;
            Vector3 move = s < 3f ? new Vector3(0f, 0f, -1f) : s < 6f ? new Vector3(0.3f, 0f, -0.8f) : s < 8f ? new Vector3(0f, 0.8f, -0.6f) : Vector3.Zero;
            Vector3 turn = s < 3f ? Vector3.Zero : s < 6f ? new Vector3(0f, 0.6f, 0f) : s < 8f ? new Vector3(0.15f, -0.5f, 0f) : Vector3.Zero;
            ship.Flight.Input = PilotInput.Hands(move, turn, boost: t == 30);
            yield return 0;
            worst = MathF.Max(worst, N.Vector3.Distance(p.Body.InParentPosition, startLocal));
            maxSpeed = MathF.Max(maxSpeed, ship.Body.InParentVelocity.Length());
            turned = MathF.Max(turned, MathF.Abs(MathX.WrapAngle(MathX.Heading(ship.Body.InParentRotation) - startHeading)));
            stayed &= p.OnHull == ship;
        }
        Check(joined && stayed && worst < 0.15f && maxSpeed > 40f && turned > 1f,
            $"a player who lands on a hull joins its cabin world, and stays put on the outer hull through a 10 s manoeuvre (boost to {maxSpeed:F0} m/s, " +
            $"a {Units.Degrees(turned):F0}° turn, a climb, a stop): never more than {worst * 100f:F1} cm from where they stood");
        N.Vector3 look = p.WorldLook();
        float lookHeading = MathF.Atan2(-look.X, -look.Z);
        Check(MathF.Abs(MathX.WrapAngle(lookHeading - MathX.Heading(ship.Body.InParentRotation))) < 0.05f,
            "and their view turned with the ship (it lives in the ship's frame)");

        // Weather reaches a rider out on the hull, bridged into the cabin world, against their
        // motion relative to the hull: flying through still air is no wind at all, a storm is.
        ship.Flight.Input = PilotInput.Hands(Vector3.Forward);
        for (int i = 0; i < 60; i++) yield return 0;
        float airspeed = ship.Body.InParentVelocity.Length(), stillAir = p.Body.LastForce(ForceKind.Weather).Length();
        _w.Weather.Calm = false;
        _w.Weather.Sim.Snap(WeatherKind.DustStorm);
        for (int i = 0; i < 5; i++) yield return 0;
        N.Vector3 wind = _w.Weather.Sim.WindAt(p.Body.WorldPosition.ToGodot()).ToNumerics();
        N.Vector3 push = Riding.DirectionToWorld(ship.Body, p.Body.LastForce(ForceKind.Weather));
        bool stillOn = p.OnHull == ship;
        _w.Weather.Calm = true;
        Check(stillAir < 1f && stillOn && push.Length() > 10f && N.Vector3.Dot(push, wind) > 0.95f * push.Length() * wind.Length(),
            $"weather reaches the rider on the hull relative to it: flying at {airspeed:F0} m/s through still air pushes them {stillAir:F1} N; " +
            $"a {wind.Length():F0} m/s dust-storm wind pushes them {push.Length():F0} N along it, and they keep their feet");

        // A jump lets go at once, with the ship's velocity there plus the jump. Back over the map
        // first (the rider goes wherever the ship goes), so the jump lands on ground.
        ship.Vessel.Place(ship.Body, new N.Vector3(-70f, 75f, 40f), -MathF.PI / 2f);
        ship.Binding.Teleport();
        ship.Flight.Input = PilotInput.Hands(Vector3.Forward);
        for (int i = 0; i < 90; i++) yield return 0;
        bool onBefore = p.OnHull == ship;
        N.Vector3 up = Riding.DirectionToWorld(ship.Body, p.Body.InParentUp);
        p.Legs.Jump = true;
        yield return 0;
        p.Legs.Jump = false;
        bool letGo = p.Body.Frame == null && p.Node.GetParent() == _w;
        N.Vector3 hullVelocity = ship.Body.InParentPointVelocity(p.Body.InParentPosition);
        N.Vector3 relative = p.Body.WorldVelocity - hullVelocity;
        float along = N.Vector3.Dot(relative, up), across = (relative - up * along).Length();
        Check(onBefore && letGo && MathF.Abs(along - p.Legs.JumpSpeed) < 0.5f && across < 0.2f && hullVelocity.Length() > 20f,
            $"a jump lets go of the ship at once, and the player keeps the ship's {hullVelocity.Length():F0} m/s plus the jump " +
            $"({along:F2} m/s up off the hull, {across:F2} m/s astray)");
        for (int i = 0; i < 3; i++) yield return 0;
        _w.Remove(ship);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    IEnumerable<int> LandingOnMovingHull()
    {
        Ship ship = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(-60f, 80f, 60f), MathF.PI / 2f, landed: false);
        ship.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.6f);
        for (int i = 0; i < 120; i++) yield return 0;
        ship.Flight.Input = PilotInput.Autopilot; // holds its course and speed
        for (int i = 0; i < 10; i++) yield return 0;
        Player p = _w.Player;
        N.Vector3 drop = ship.Body.InParentPoint(OnRoof + N.Vector3.UnitY * 1.5f);
        p.PlaceOutside(drop, ship.Body.InParentPointVelocity(drop) - N.Vector3.UnitY * 1.5f);
        N.Vector3 last = p.Body.WorldVelocity, lastPos = p.Body.WorldPosition;
        float jolt = float.NaN, jump = float.NaN, slipBefore = 0f, slipAfter = 0f, fall = 0f, settled = float.NaN;
        int afterTicks = -1;
        for (int t = 0; t < 120 && afterTicks < 60; t++)
        {
            yield return 0;
            N.Vector3 v = p.Body.WorldVelocity, pos = p.Body.WorldPosition;
            N.Vector3 n = Riding.DirectionToWorld(ship.Body, N.Vector3.UnitY);
            if (afterTicks < 0 && p.OnHull == ship)
            {
                // The tick it joined: along the hull nothing changes; only the fall into the roof stops.
                N.Vector3 dv = v - last, slip = last - ship.Body.InParentPointVelocity(pos);
                fall = -N.Vector3.Dot(slip, n);
                slipBefore = (slip - n * N.Vector3.Dot(slip, n)).Length();
                jolt = (dv - n * N.Vector3.Dot(dv, n)).Length();
                jump = N.Vector3.Distance(pos, lastPos + last * Dt);
                afterTicks = 0;
            }
            else if (afterTicks >= 0)
            {
                afterTicks++;
                N.Vector3 rel = v - ship.Body.InParentPointVelocity(pos);
                if (afterTicks == 1) slipAfter = rel.Length();
                settled = rel.Length();
            }
            last = v;
            lastPos = pos;
        }
        float speed = ship.Body.InParentVelocity.Length();
        Check(afterTicks >= 60 && p.OnHull == ship && jolt < 0.3f && jump < 0.1f && slipAfter < slipBefore + 0.3f && settled < 0.05f && speed > 15f,
            $"landing on a hull flying at {speed:F0} m/s joins it without a jolt: the world velocity along the hull changes by {jolt:F2} m/s and the position by " +
            $"{jump * 100f:F1} cm at the join (only the {fall:F1} m/s fall stops); sliding {slipBefore:F2} m/s on it as they land, {slipAfter:F2} m/s a tick later, " +
            $"then their feet hold ({settled:F3} m/s)");
        _w.Remove(ship);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    IEnumerable<int> CabinRider()
    {
        Ship ship = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(30f, 90f, -20f), 0f, landed: false);
        Player p = _w.Player;
        p.PlaceAboard(ship, new N.Vector3(0f, 0.3f, -1f));
        ship.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.5f);
        for (int i = 0; i < 40; i++) yield return 0;
        N.Vector3 start = p.Body.InParentPosition;
        float rolled = 0f, worst = 0f;
        bool aboard = true;
        int floorTicks = 0, ticks = 0;
        while (rolled < MathF.Tau && ticks < 600)
        {
            ship.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.5f, new Vector3(0f, 0f, 1f));
            yield return 0;
            ticks++;
            rolled += MathF.Abs(ship.Vessel.LocalSpin.Z) * Dt;
            worst = MathF.Max(worst, N.Vector3.Distance(p.Body.InParentPosition, start));
            aboard &= p.Aboard == ship && !p.Body.OnOuterHull;
            if (p.Body.OnFloor) floorTicks++;
        }
        Check(aboard && rolled >= MathF.Tau && worst < 0.05f && floorTicks >= ticks - 2,
            $"a player in the cabin stays put through a barrel roll ({Units.Degrees(rolled):F0}° in {ticks * Dt:F1} s): on the floor, " +
            $"{worst * 100f:F2} cm from where they stood, because the cabin world never moves and the core's gravity points at the floor");

        // Walking in the cabin while it flies: the walk is in ship-local metres. Down the
        // starboard side, clear of the seat, toward the windscreen: on its deck, where a person stands.
        ship.Flight.Input = PilotInput.Hands(Vector3.Forward);
        p.PlaceAboard(ship, StandNear(ship.Structure, new N.Vector3(1.0f, 0f, 0.5f)));
        p.Yaw = 0f; // facing the windscreen
        p.Pitch = 0f;
        for (int i = 0; i < 10; i++) yield return 0;
        N.Vector3 from = p.Body.InParentPosition;
        N.Vector3 worldFrom = p.Body.WorldPosition;
        for (int i = 0; i < 30; i++)
        {
            p.Legs.Move = new N.Vector2(0f, -1f);
            yield return 0;
        }
        p.Legs.Move = N.Vector2.Zero;
        float walked = from.Z - p.Body.InParentPosition.Z, flown = N.Vector3.Distance(p.Body.WorldPosition, worldFrom);
        Check(p.Aboard == ship && walked > 2f && walked < 3f && flown > 15f,
            $"walking forward in the cabin for 0.5 s covers {walked:F1} m of deck while the ship carries them {flown:F0} m");

        // Core gravity is built in and toggleable, and costs no power. Off in the air, the planet's
        // own gravity reaches into the cabin (turned into the ship's frame); on, ship-down again.
        ship.Flight.Input = PilotInput.LetGo;
        ship.Body.Core.On = false;
        for (int i = 0; i < 30; i++) yield return 0;
        N.Vector3 planet = MathX.Unrotate(ship.Body.InParentRotation, _w.Physics.Zone.At(p.Body.WorldPosition));
        bool planetDown = N.Vector3.Distance(_w.Physics.GravityAt(p.Body), planet) < 1e-4f && planet.Length() > 9f && !p.Legs.Floating;
        ship.Body.Core.On = true;
        for (int i = 0; i < 60; i++) yield return 0;
        Check(planetDown && p.Body.OnFloor && N.Vector3.Distance(_w.Physics.GravityAt(p.Body), ship.Body.Core.Local) < 1e-4f,
            "core gravity toggles off (in the air, the planet's gravity reaches in) and on again (ship-down, on the floor)");
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        _w.Remove(ship);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    /// <summary>What a walk on a hull saw.</summary>
    sealed class HullWalk
    {
        public bool Stayed = true;
        public float LongestOff, Rolled, LowestUp = 1f;
        public int Edges, Walls, Steps, Ticks, OffFloor;
    }

    /// <summary>
    /// Walks the player forward on a ship until <paramref name="done"/> says so (or time runs out),
    /// noting whether they ever left its cabin world and the longest they were out of contact.
    /// </summary>
    IEnumerable<int> WalkOn(Ship ship, HullWalk log, Func<Player, bool> done, int maxTicks, float speed = 1f, bool rolling = false, Player who = null)
    {
        Player p = who ?? _w.Player;
        int edges = p.Binding.EdgesCrossed, walls = p.Binding.WallsClimbed, steps = p.Binding.StepsTaken;
        for (int t = 0; t < maxTicks; t++)
        {
            if (rolling) ship.Flight.Input = PilotInput.Hands(Vector3.Zero, new Vector3(0f, 0f, 1f));
            p.Legs.Move = new N.Vector2(0f, -speed);
            yield return 0;
            log.Ticks++;
            log.Stayed &= ship == null ? p.Body.Frame == null : p.Aboard == ship;
            log.LongestOff = MathF.Max(log.LongestOff, Riding.OutOfContactFor(p.Body));
            log.LowestUp = MathF.Min(log.LowestUp, p.Body.InParentUp.Y);
            if (!p.Body.OnFloor) log.OffFloor++;
            if (ship?.Vessel != null) log.Rolled += MathF.Abs(ship.Vessel.LocalSpin.Z) * Dt;
            if (done(p)) break;
        }
        p.Legs.Move = N.Vector2.Zero;
        log.Edges += p.Binding.EdgesCrossed - edges;
        log.Walls += p.Binding.WallsClimbed - walls;
        log.Steps += p.Binding.StepsTaken - steps;
    }

    /// <summary>A ship in orbit (100 m above the atmosphere), still, its core gravity on (or off).</summary>
    Ship InOrbit(string blueprint, N.Vector3 spot, bool coreGravity = true, bool doorsOpen = false)
    {
        Structure s = _w.LoadBlueprint(blueprint);
        if (doorsOpen)
            foreach (var (p, _) in s.Blocks().Where(b => s.TypeOf(b.block).IsDoor).ToList()) Building.Toggle(s, p);
        Ship ship = _w.SpawnVessel(s, new N.Vector3(spot.X, _w.Physics.Zone.Ceiling + 100f + spot.Y, spot.Z), 0f, landed: false);
        ship.Flight.Input = PilotInput.LetGo;
        ship.Body.Core.On = coreGravity;
        ship.Cabin.SetGravity(ship.Body.Core);
        return ship;
    }

    void Still(Ship ship)
    {
        ship.Flight.Input = PilotInput.LetGo;
        ship.Vessel.Place(ship.Body, ship.Body.InParentPosition, 0f);
        ship.Binding.Teleport();
    }

    /// <summary>
    /// Out on a hull, down is the gravity the rider is in, as inside: in orbit, the ship's core
    /// gravity. It holds them to the roof whatever the ship does; nothing holds them to its sides.
    /// </summary>
    IEnumerable<int> SpaceWalk()
    {
        Ship ship = InOrbit(SandboxWorld.Shuttle, new N.Vector3(30f, 0f, -20f));
        Player p = _w.Player;
        p.PlaceAboard(ship, OnRoof);
        for (int i = 0; i < 20; i++) yield return 0;
        float grace = _w.Rules.Riding.LetGoAfter;
        bool held = p.OnHull == ship && !p.Binding.MagBoots && p.Body.OnFloor && _w.Physics.Zone.At(ship.Body.InParentPosition) == N.Vector3.Zero
                    && N.Vector3.Distance(_w.Physics.GravityAt(p.Body), ship.Body.Core.Local) < 1e-4f;

        // A barrel roll in space, with someone on the roof.
        N.Vector3 start = p.Body.InParentPosition;
        float rolled = 0f, worst = 0f;
        bool stayed = true;
        int floorTicks = 0, ticks = 0;
        while (rolled < MathF.Tau && ticks < 600)
        {
            ship.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.1f, new Vector3(0f, 0f, 1f));
            yield return 0;
            ticks++;
            rolled += MathF.Abs(ship.Vessel.LocalSpin.Z) * Dt;
            worst = MathF.Max(worst, N.Vector3.Distance(p.Body.InParentPosition, start));
            stayed &= p.OnHull == ship;
            if (p.Body.OnFloor) floorTicks++;
        }
        Check(held && stayed && rolled >= MathF.Tau && worst < 0.05f && floorTicks >= ticks - 2,
            $"in orbit, out on the hull down is the core's gravity: a player on the roof stays put through a barrel roll ({Units.Degrees(rolled):F0}°), " +
            $"{worst * 100f:F2} cm from where they stood, held toward the ship's floor at {ship.Body.Core.Strength:0.#} m/s²");

        // Walked off the roof to starboard, nothing turns them onto the side: they go down the
        // bevel, off the edge, fall ship-down and let go of the ship.
        Still(ship);
        p.PlaceAboard(ship, RoofEdge);
        p.Yaw = -MathF.PI / 2f; // facing starboard
        p.Pitch = 0f;
        for (int i = 0; i < 20; i++) yield return 0;
        string before = $"on the roof {p.OnHull == ship}, the ship at {ship.Body.InParentVelocity.Length():F1} m/s turning {Units.Degrees(ship.Body.InParentAngularVelocity.Length()):F0}°/s, frozen {ship.Vessel.Frozen}, settling {ship.Vessel.Settling}, on floor {ship.Body.OnFloor}, underfoot {ship.Body.Underfoot?.Kind}";
        var off = new HullWalk();
        string rescued = "";
        void Rescued(RescueInfo r) { if (r.Body == p.Body) rescued = $"; rescued out of {r.Inside} from {r.From} to {r.To}"; }
        _w.Physics.Rescued += Rescued;
        string stuckAt = "";
        bool Off(Player q)
        {
            if (stuckAt == "" && q.Body.Frame != null && _w.Physics.Stuck.IsStuck(q.Body, out string what))
                stuckAt = $"; first inside {what} at {q.Body.InParentPosition} on the ship, up {q.Body.InParentUp}, on floor {q.Body.OnFloor}, hull {q.Body.OnOuterHull}";
            return q.Body.Frame == null;
        }
        foreach (int x in WalkOn(ship, off, Off, 240)) yield return x;
        _w.Physics.Rescued -= Rescued;
        rescued += stuckAt;
        N.Vector3 fall = MathX.Unrotate(ship.Body.InParentRotation, p.Body.InParentVelocity - ship.Body.InParentPointVelocity(p.Body.InParentPosition));
        Check(p.Body.Frame == null && off.Edges == 0 && off.Walls == 0 && off.LowestUp > 0.999f && fall.Y < -1f,
            $"walked off the roof's edge, nothing carries them onto the hull's side: they fall off it ship-down ({-fall.Y:F1} m/s) " +
            $"and let go of the ship after {off.LongestOff:F2} s out of contact, never turned off ship-up ({before} before the walk; {off.Ticks} ticks walked, " +
            $"{MathX.Unrotate(ship.Body.InParentRotation, p.Body.WorldPosition - ship.Body.InParentPosition)} off the ship after{rescued})");
        for (int i = 0; i < 5; i++) yield return 0;

        // Knocked off the roof by a bump that throws them clear for less than the grace time: still aboard.
        Still(ship);
        p.PlaceAboard(ship, OnRoof);
        for (int i = 0; i < 10; i++) yield return 0;
        _w.Physics.AddImpulse(p.Body, N.Vector3.UnitY * p.Body.Mass * 1.6f, ForceKind.Other);
        float bumped = 0f;
        bool kept = true;
        for (int i = 0; i < 60; i++)
        {
            yield return 0;
            bumped = MathF.Max(bumped, Riding.OutOfContactFor(p.Body));
            kept &= p.OnHull == ship;
        }
        Check(kept && bumped > 0.15f && bumped < grace && p.Body.OnFloor,
            $"a bump that throws a rider off the hull for {bumped:F2} s (under the {grace:0.0#} s grace) doesn't let go of the ship: its gravity brings them back down");

        // Knocked off hard: they let go and drift off with their inertia.
        _w.Physics.AddImpulse(p.Body, N.Vector3.UnitY * p.Body.Mass * 6f, ForceKind.Other);
        int until = 0;
        while (p.Body.Frame != null && until++ < 60) yield return 0;
        bool knockedOff = p.Body.Frame == null;
        N.Vector3 v0 = p.Body.InParentVelocity;
        float d0 = N.Vector3.Distance(p.Body.InParentPosition, ship.Body.InParentPosition);
        float drift = 0f;
        int rescuesBefore = _rescues.Count;
        for (int i = 0; i < 60; i++)
        {
            yield return 0;
            drift = MathF.Max(drift, N.Vector3.Distance(p.Body.InParentVelocity, v0));
        }
        float d1 = N.Vector3.Distance(p.Body.InParentPosition, ship.Body.InParentPosition);
        N.Vector3 away = v0 - ship.Body.InParentVelocity;
        Check(knockedOff && drift < 1e-3f && d1 - d0 > 0.9f * away.Length() && away.Length() > 1f,
            $"knocked off hard, a rider lets go after {until * Dt:F2} s and drifts away with their inertia in space ({away.Length():F1} m/s, " +
            $"{d1 - d0:F1} m in 1 s, velocity unchanged to {drift:F4} m/s; {_rescues.Count - rescuesBefore} rescues{(_rescues.Count > rescuesBefore ? $", from {_rescues[^1].Inside}" : "")})");

        // A jump from the roof of a ship under way lets go at once and drifts away, with the
        // ship's velocity plus the jump, while the ship flies on.
        Still(ship);
        ship.Flight.Input = PilotInput.Hands(Vector3.Forward * 0.3f);
        p.PlaceAboard(ship, OnRoof);
        for (int i = 0; i < 40; i++) yield return 0;
        bool onRoof = p.OnHull == ship && p.Body.OnFloor;
        N.Vector3 up = Riding.DirectionToWorld(ship.Body, p.Body.InParentUp);
        p.Legs.Jump = true;
        yield return 0;
        p.Legs.Jump = false;
        bool jumped = p.Body.Frame == null;
        N.Vector3 rel = p.Body.InParentVelocity - ship.Body.InParentPointVelocity(p.Body.InParentPosition);
        N.Vector3 vj = p.Body.InParentVelocity, shipThen = ship.Body.InParentVelocity;
        float j0 = N.Vector3.Distance(p.Body.InParentPosition, ship.Body.InParentPosition), coast = 0f;
        for (int i = 0; i < 60; i++)
        {
            yield return 0;
            coast = MathF.Max(coast, N.Vector3.Distance(p.Body.InParentVelocity, vj));
        }
        float j1 = N.Vector3.Distance(p.Body.InParentPosition, ship.Body.InParentPosition);
        Check(onRoof && jumped && N.Vector3.Dot(rel, up) > 0.9f * p.Legs.JumpSpeed && (rel - up * N.Vector3.Dot(rel, up)).Length() < 0.2f
              && coast < 1e-3f && j1 - j0 > 3f && shipThen.Length() > 5f,
            $"a jump from the roof lets go at once: the player keeps the ship's {shipThen.Length():F0} m/s plus the jump, {N.Vector3.Dot(rel, up):F1} m/s " +
            $"up off it, and drifts on with exactly that velocity ({j1 - j0:F1} m apart after 1 s)");
        _w.Remove(ship);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    IEnumerable<int> Airlock()
    {
        Ship ship = InOrbit(SandboxWorld.Shuttle, new N.Vector3(-30f, 0f, -40f), doorsOpen: true);
        Player p = _w.Player;
        p.PlaceAboard(ship, OnStep); // on the step behind the open hatch
        p.Yaw = 0f; // facing the door
        p.Pitch = 0f;
        for (int i = 0; i < 10; i++) yield return 0;
        bool porch = p.OnHull == ship && !p.Binding.MagBoots && p.Body.OnFloor
                     && N.Vector3.Distance(_w.Physics.GravityAt(p.Body), ship.Body.Core.Local) < 1e-4f;
        var walk = new HullWalk();
        foreach (int x in WalkOn(ship, walk, q => q.Body.InParentPosition.Z < 4f, 120)) yield return x;
        for (int i = 0; i < 20; i++) yield return 0;
        bool inside = p.Aboard == ship && !p.Body.OnOuterHull && p.Body.OnFloor
                      && N.Vector3.Distance(_w.Physics.GravityAt(p.Body), ship.Body.Core.Local) < 1e-4f;
        Check(porch && inside && walk.Stayed && walk.LongestOff < 0.05f && p.Body.InParentUp.Y > 0.999f,
            "walking from the porch on the outer hull in through the door never leaves the ship's cabin world: the core's gravity outside and in");

        // Core off in orbit: they float inside, and floating out of the door nothing holds them to
        // the hull (there is no gravity out there either): they let go of the ship and drift off.
        ship.Body.Core.On = false;
        ship.Cabin.SetGravity(ship.Body.Core);
        for (int i = 0; i < 10; i++) yield return 0;
        bool floating = p.Legs.Floating && _w.Physics.GravityAt(p.Body) == N.Vector3.Zero;
        bool stayed = true;
        int ticks = 0;
        while (!p.Body.OnOuterHull && ticks++ < 180)
        {
            p.Legs.Move = new N.Vector2(0f, 0.5f); // backwards, out of the door
            yield return 0;
            stayed &= p.Aboard == ship;
        }
        p.Legs.Move = N.Vector2.Zero;
        bool outside = p.OnHull == ship;
        int drifting = 0;
        while (p.Body.Frame != null && drifting++ < 120) yield return 0;
        Check(floating && stayed && outside && p.Body.Frame == null && p.Legs.Floating,
            $"with core gravity off in orbit they float inside; floating out of the door nothing holds them to the hull: " +
            $"they let go of the ship {drifting * Dt:F2} s later and drift off, weightless");
        _w.Remove(ship);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    /// <summary>
    /// Out on a hull, down is the gravity the rider is in: a hull's walls and underside can't be
    /// walked on, and a low lip is still just a step. On the Deck Barge in orbit, under its core gravity.
    /// </summary>
    IEnumerable<int> HullWalls()
    {
        Ship barge = InOrbit("barge.gbp", new N.Vector3(-20f, 0f, 30f));
        Player p = _w.Player;
        float stepHeight = _w.Rules.Walking.StepHeight, grace = _w.Rules.Riding.LetGoAfter;

        // Into the superstructure's side, two blocks (2 m) tall: a wall, never a floor.
        p.PlaceAboard(barge, new N.Vector3(-0.25f, 0.53f, 2.0f));
        p.Yaw = 0f; // facing the superstructure
        p.Pitch = 0f;
        for (int i = 0; i < 10; i++) yield return 0;
        var wall = new HullWalk();
        foreach (int x in WalkOn(barge, wall, _ => false, 90)) yield return x; // 1.5 s pushing into it
        for (int i = 0; i < 10; i++) yield return 0;
        bool stopped = p.OnHull == barge && p.Body.OnFloor && p.Body.InParentUp.Y > 0.999f && MathF.Abs(p.Body.InParentPosition.Y - 0.5f) < 0.05f
                       && p.Body.InParentPosition.Z > 0.75f && p.Body.InParentPosition.Z < 1.3f;
        Check(wall.Stayed && stopped && wall.Walls == 0 && wall.Edges == 0 && wall.LowestUp > 0.999f && wall.OffFloor == 0,
            $"in orbit under the barge's core gravity, walking 1.5 s into its superstructure's side (2 m, over the {stepHeight:0.0#} m step height) stops the player " +
            $"against it on the deck ({p.Body.InParentPosition.Z - 0.75f:F2} m off it): a hull's wall is never walked onto");

        // Off the deck's square edge: nothing carries them round onto its side or underside; they
        // drop off it, ship-down, and let go of the barge.
        p.PlaceAboard(barge, new N.Vector3(-2.5f, 0.53f, -2.5f));
        p.Yaw = MathF.PI / 2f; // facing port
        for (int i = 0; i < 10; i++) yield return 0;
        var edge = new HullWalk();
        foreach (int x in WalkOn(barge, edge, q => q.Body.Frame == null, 240)) yield return x;
        N.Vector3 fall = MathX.Unrotate(barge.Body.InParentRotation, p.Body.InParentVelocity - barge.Body.InParentPointVelocity(p.Body.InParentPosition));
        Check(p.Body.Frame == null && edge.Edges == 0 && edge.LowestUp > 0.999f && fall.Y < -1f && p.Body.InParentPosition.X < -4.75f,
            $"walked off the deck's square edge they drop past its side ship-down ({-fall.Y:F1} m/s) and let go of the barge: its underside can't be walked on");
        for (int i = 0; i < 5; i++) yield return 0;

        // A lip half a block tall is a step: up onto it without a stop and down off the far side
        // (inboard, from the strip of deck outside it, so there is deck to come down on).
        p.PlaceAboard(barge, new N.Vector3(3.25f, 0.53f, -2.5f));
        p.Yaw = MathF.PI / 2f; // facing port, the starboard lip just ahead
        for (int i = 0; i < 10; i++) yield return 0;
        var lip = new HullWalk();
        foreach (int x in WalkOn(barge, lip, q => q.Body.InParentPosition.X < 1.2f, 120)) yield return x;
        int settle = 0;
        while (!p.Body.OnFloor && settle++ < 60) yield return 0;
        for (int i = 0; i < 10; i++) yield return 0;
        bool over = p.OnHull == barge && p.Body.OnFloor && p.Body.InParentUp.Y > 0.999f && p.Body.InParentPosition.X < 1.9f && MathF.Abs(p.Body.InParentPosition.Y - 0.5f) < 0.05f;
        float drop = (lip.OffFloor + settle) * Dt;
        Check(lip.Stayed && over && lip.Steps >= 1 && lip.Walls == 0 && lip.LongestOff < grace && drop < 0.35f,
            $"out on the hull a lip half a block ({barge.Structure.Grid.CellSize * 0.5f:0.0#} m) tall, under the {stepHeight:0.0#} m step height, is a step: " +
            $"the player walks up onto it without a stop and off the far side (a {drop:F2} s drop), never letting go of the hull");

        // A stair of three half-block steps, climbed without a pause.
        p.PlaceAboard(barge, new N.Vector3(-3.25f, 0.53f, 3.4f));
        p.Yaw = 0f; // facing up the stair
        for (int i = 0; i < 10; i++) yield return 0;
        var stair = new HullWalk();
        foreach (int x in WalkOn(barge, stair, q => q.Body.InParentPosition.Z < 0.3f, 180)) yield return x;
        for (int i = 0; i < 10; i++) yield return 0;
        bool top = p.OnHull == barge && p.Body.OnFloor && p.Body.InParentUp.Y > 0.999f && MathF.Abs(p.Body.InParentPosition.Y - 2.0f) < 0.05f;
        Check(stair.Stayed && top && stair.Steps >= 3 && stair.Walls == 0 && stair.LongestOff < grace,
            $"and a stair of three half-block steps is walked straight up ({stair.Steps} steps, 1.5 m up in {stair.Ticks * Dt:F2} s), never letting go of the hull");
        _w.Remove(barge);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    /// <summary>Steps in the cabin under core gravity, and on terrain under the planet's.</summary>
    IEnumerable<int> StepsEverywhere()
    {
        float stepHeight = _w.Rules.Walking.StepHeight;

        // The same lip across the floor of the barge's deckhouse, under core gravity.
        Ship barge = InOrbit("barge.gbp", new N.Vector3(-20f, 0f, 30f));
        Player p = _w.Player;
        p.PlaceAboard(barge, new N.Vector3(-0.25f, 0.53f, 5.2f));
        p.Yaw = MathF.PI; // facing aft, the lip ahead
        p.Pitch = 0f;
        for (int i = 0; i < 20; i++) yield return 0;
        bool indoors = p.Aboard == barge && !p.Body.OnOuterHull;
        var cabin = new HullWalk();
        // On until back down on the floor beyond the lip (a half block is stepped down off, as any step).
        foreach (int x in WalkOn(barge, cabin, r => r.Body.InParentPosition.Z > 7.6f && r.Body.OnFloor && r.Body.InParentPosition.Y < 0.55f, 180)) yield return x;
        int settle = 0;
        while (!p.Body.OnFloor && settle++ < 60) yield return 0;
        for (int i = 0; i < 5; i++) yield return 0;
        bool inside = indoors && p.Aboard == barge && !p.Body.OnOuterHull && p.Body.OnFloor && MathF.Abs(p.Body.InParentPosition.Y - 0.5f) < 0.05f
                      && N.Vector3.Distance(_w.Physics.GravityAt(p.Body), barge.Body.Core.Local) < 1e-4f;
        float drop = (cabin.OffFloor + settle) * Dt;
        Check(cabin.Stayed && inside && cabin.Steps >= 1 && drop < 0.35f,
            $"inside a cabin under core gravity, the same half-block lip is stepped up onto without a stop, and walked off the far side: " +
            $"over it in {cabin.Ticks * Dt:F2} s, then a {drop:F2} s drop to the floor beyond, as off any step under gravity " +
            $"(feet at {p.Body.InParentPosition.Y:F2} m, {cabin.Steps} steps up, stayed {cabin.Stayed}, indoors {indoors}, on floor {p.Body.OnFloor}, longest off {cabin.LongestOff:F2} s)");
        _w.Remove(barge);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;

        // On terrain, in a fresh world (the landing field is level and nothing has been there).
        var view = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(2, 2) };
        AddChild(view);
        var w = new SandboxWorld { Visuals = false };
        view.AddChild(w);
        w.Weather.Calm = true;
        for (int i = 0; i < 3; i++) yield return 0;
        Player q = w.Player;

        // A 0.5 m ledge on the world layer: a trimesh like the terrain's own collision, with the
        // sheer face the terrain's smooth mesh never makes, on the level field.
        N.Vector3 field = w.Ground(-12f, -10f);
        var ledge = new StaticBody3D { Name = "Ledge", CollisionLayer = Layers.World, CollisionMask = 0 };
        var box = new BoxMesh { Size = new Vector3(2f, 0.5f, 3f) };
        ledge.AddChild(new CollisionShape3D { Shape = box.CreateTrimeshShape() });
        w.AddChild(ledge);
        ledge.GlobalPosition = (field + new N.Vector3(-1f, 0.25f, 0f)).ToGodot(); // x -14..-12, z -11.5..-8.5
        q.PlaceOutside(field + new N.Vector3(1.5f, 0.05f, 0f));
        q.Yaw = MathF.PI / 2f; // facing west, at the ledge
        q.Pitch = 0f;
        for (int i = 0; i < 20; i++) yield return 0;
        var onLedge = new HullWalk();
        foreach (int x in WalkOn(null, onLedge, r => r.Body.InParentPosition.X < field.X - 1.2f, 120, who: q)) yield return x;
        for (int i = 0; i < 10; i++) yield return 0;
        float rise = q.Body.InParentPosition.Y - field.Y;
        Check(onLedge.Stayed && onLedge.Steps >= 1 && onLedge.OffFloor == 0 && q.Body.OnFloor && MathF.Abs(rise - 0.5f) < 0.05f,
            $"on terrain, walking into a sheer 0.5 m ledge steps the player up onto it ({rise:F2} m) without leaving the floor; nothing over {stepHeight:0.0#} m would be");

        // The steepest edge the terrain itself makes: one layer of cells dug out of the level
        // field leaves a 1 m drop over 2 m of smooth slope, walked up out of without a stop.
        var cells = new List<TInt3>();
        for (int x = 6; x < 11; x++)
            for (int z = -12; z < -8; z++)
                cells.Add(new TInt3(x, w.Store.TopSolid(x, z), z));
        w.Terrain.DigCells(cells);
        for (int i = 0; i < 3; i++) yield return 0;
        N.Vector3 pit = new(8.5f, w.GroundTop(8.5f, -10f), -10f);
        q.PlaceOutside(pit + N.Vector3.UnitY * 0.05f);
        q.Yaw = MathF.PI / 2f; // facing west, up the dug edge
        for (int i = 0; i < 20; i++) yield return 0;
        float floorY = q.Body.InParentPosition.Y;
        var dug = new HullWalk();
        float slowest = float.PositiveInfinity;
        foreach (int x in WalkOn(null, dug, r =>
        {
            if (r.Body.InParentPosition.X < 8f && r.Body.InParentPosition.X > 4.5f) slowest = MathF.Min(slowest, MathX.Flat(r.Body.InParentVelocity).Length()); // once up to speed
            return r.Body.InParentPosition.X < 3.5f;
        }, 120, who: q)) yield return x;
        float climbed = q.Body.InParentPosition.Y - floorY;
        Check(dug.Stayed && dug.OffFloor == 0 && climbed > 0.9f && slowest > 3f,
            $"and the steepest edge the terrain itself makes (one dug layer: {climbed:F2} m up over 2 m of slope) is walked up out of without leaving the floor, never slower than {slowest:F1} m/s");
        view.GetParent().RemoveChild(view);
        view.QueueFree();
        yield return 0;
    }

    // ==== Hover rover over a trench, gear on dug ground ==========================================

    IEnumerable<int> RoverTrench()
    {
        Ship rover = _w.Rover;
        float laneZ = SandboxTerrain.LaneZ;
        rover.Vessel.Place(rover.Body, _w.Ground(-40f, laneZ) + N.Vector3.UnitY * 2.3f, -MathF.PI / 2f);
        rover.Binding.Teleport();
        for (int i = 0; i < 60; i++) yield return 0;
        int trench = 0;
        for (int dz = -7; dz <= 7; dz++)
            for (int x = 0; x < 2; x++)
                if (_w.GroundTop(x + 0.5f, laneZ + dz) < _w.Store.Source.SurfaceHeight(x + 0.5f, laneZ + dz) - 1.5f) trench++;
        _impacts.Clear();
        float lowest = float.PositiveInfinity;
        for (int t = 0; t < 300 && rover.Body.InParentPosition.X < 20f; t++)
        {
            rover.Flight.Input = PilotInput.Hands(new Vector3(0f, 0f, -0.5f));
            yield return 0;
            float x = rover.Body.InParentPosition.X;
            if (x > -4f && x < 6f) lowest = MathF.Min(lowest, rover.Vessel.Hover.Clearance);
        }
        rover.Flight.Input = PilotInput.LetGo;
        bool touched = _impacts.Any(i => i.Body == rover.Body && i.Other == null);
        Check(trench >= 25 && rover.Body.InParentPosition.X > 15f && !touched && lowest > 0.8f,
            $"the hover rover crosses the 2 m dug trench at {rover.Body.InParentVelocity.Length():F0} m/s without touching it: its engines dip to {lowest:F2} m over the hole (ride height 1.5)");
        for (int i = 0; i < 90; i++) yield return 0;
    }

    /// <summary>What one drive into a hole and out of it saw.</summary>
    sealed class HoleRun
    {
        public string Name;
        public float Depth, Seconds, NoseDown, NoseUp, Bottom, Steepest, Slew, Slowest = float.PositiveInfinity;
        public bool Bottomed, Out;
        public int Contacts, Refused;
    }

    /// <summary>
    /// Hover vessels follow the ground's attitude: the rover drives at a crawl into a pit dug the
    /// survival tool's way and into the biggest crater a crash can cut, stops at the bottom, and
    /// drives on up and out over the far rim, its nose down going in and up coming out, never stuck.
    /// </summary>
    IEnumerable<int> HoverHoles()
    {
        Ship rover = _w.Rover;
        float laneZ = SandboxTerrain.LaneZ;
        rover.Vessel.Place(rover.Body, _w.Ground(-36f, laneZ) + N.Vector3.UnitY * 2.3f, -MathF.PI / 2f);
        rover.Binding.Teleport();
        rover.Flight.Input = PilotInput.LetGo;

        // A pit dug to drive a hover vessel into: 3 m deep, a 12 m floor (the rover is 9 m long), 10 m across (it is 7),
        // and a ramp at each end dropping a metre every 2 m (27°), dug cell by cell into the lane's own ground.
        N.Vector3 pit = _w.Ground(-20f, laneZ);
        // (1 m in 1 m, at the 45° limit, the rover scraped its nose and barely crept out at 0.1 m/s.)
        const int PitDepth = 3, Run = 2;
        const float HalfFloor = 6f, Edge = HalfFloor + PitDepth * Run;
        int rimTop = _w.Store.TopSolid((int)MathF.Floor(pit.X), (int)MathF.Floor(pit.Z));
        var cells = new List<TInt3>();
        for (int x = (int)MathF.Floor(pit.X - Edge); x <= (int)MathF.Ceiling(pit.X + Edge); x++)
            for (int z = (int)MathF.Floor(pit.Z) - 5; z < (int)MathF.Floor(pit.Z) + 5; z++)
            {
                int n = Math.Clamp((int)MathF.Round((Edge - MathF.Abs(x + 0.5f - pit.X)) / Run), 0, PitDepth);
                if (n == 0) continue;
                for (int y = rimTop - n + 1; y <= _w.Store.TopSolid(x, z); y++) cells.Add(new TInt3(x, y, z));
            }
        _w.Terrain.DigCells(cells);

        // The biggest crater a crash cuts (the 6 m cap), its blast sphere where a crash puts it.
        N.Vector3 rim = _w.Ground(24f, laneZ);
        float radius = _w.Rules.Craters.MaxRadius;
        CraterResult crater = _w.Terrain.Crater(rim + N.Vector3.UnitY * radius * _w.Rules.Craters.Lift, radius);
        _w.Physics.NotifyChanged(crater.Changed);
        for (int i = 0; i < 3; i++) yield return 0;

        var runs = new List<HoleRun>();
        foreach (var (name, centre, from, beyond) in new[] { ("dug pit with 27° ramps", pit, -44f, Edge + 6f), ("crater", rim, 8f, 14f) })
        {
            var run = new HoleRun { Name = name, Depth = centre.Y - _w.GroundTop(centre.X, centre.Z) };
            foreach (int x in ThroughHole(rover, centre, from, beyond, run)) yield return x;
            runs.Add(run);
            GD.Print($"INFO  {name}: {run.Depth:F1} m deep; in and out in {run.Seconds:F1} s, nose {run.NoseDown:F0}° down going in and {run.NoseUp:F0}° up coming out, " +
                     $"steepest grade ahead {run.Steepest:F0}°, slowest climbing {run.Slowest:F1} m/s, slewed {run.Slew:F1}°, {run.Contacts} hull contacts, {run.Refused} ticks refused");
        }
        foreach (HoleRun run in runs)
            Check(run.Depth > 2f && run.Bottomed && run.Out && run.Slowest > 1f && run.NoseDown < -8f && run.NoseUp > 8f && run.Slew < 3f,
                $"the hover rover drives at a crawl into a {run.Name} {run.Depth:F1} m deep, stops at the bottom ({run.Bottom:F1} m down) and drives on up and out " +
                $"over the far rim in {run.Seconds:F1} s, following the ground: nose {-run.NoseDown:F0}° down going in, {run.NoseUp:F0}° up coming out, " +
                $"never slower than {run.Slowest:F1} m/s on the way out (steepest grade ahead {run.Steepest:F0}°, under the {_w.Rules.Hover.MaxSlope:0}° limit), " +
                $"never turned more than {run.Slew:F1}° off its heading with nobody steering");

        // A cliff is still refused: driven west from the basin at the bank, which rises 13 m in about 5 m.
        N.Vector3 basin = _w.Ground(68f, -30f);
        rover.Vessel.Place(rover.Body, basin + N.Vector3.UnitY * 2.3f, MathF.PI / 2f);
        rover.Binding.Teleport();
        int refused = 0;
        float highest = float.NegativeInfinity, west = float.PositiveInfinity;
        for (int t = 0; t < 360; t++)
        {
            rover.Flight.Input = PilotInput.Hands(new Vector3(0f, 0f, -0.15f));
            yield return 0;
            if (rover.Vessel.Hover.SlopeRefused) refused++;
            highest = MathF.Max(highest, rover.Vessel.Hover.GroundRef - basin.Y);
            west = MathF.Min(west, rover.Body.InParentPosition.X);
        }
        float bankTop = _w.Ground(44f, -30f).Y - basin.Y;
        Check(refused > 60 && highest < 0.5f * bankTop && west > 50f,
            $"and a cliff is still refused: driven at the {bankTop:F0} m bank from the basin, it climbs no more than {highest:F1} m of it and stops at its foot " +
            $"({refused * Dt:F1} s refused, never west of x {west:F0})");
        rover.Flight.Input = PilotInput.LetGo;
        for (int i = 0; i < 30; i++) yield return 0;
    }

    /// <summary>Drives the rover east along the lane from <paramref name="from"/> into a hole, stops it at the bottom, then drives it out.</summary>
    IEnumerable<int> ThroughHole(Ship rover, N.Vector3 centre, float from, float beyond, HoleRun run)
    {
        rover.Vessel.Place(rover.Body, _w.Ground(from, centre.Z) + N.Vector3.UnitY * 2.3f, -MathF.PI / 2f);
        rover.Binding.Teleport();
        N.Vector3 heading = N.Vector3.Normalize(MathX.Flat(MathX.Forward(rover.Body.InParentRotation)));
        void Slew() => run.Slew = MathF.Max(run.Slew, Units.Degrees(MathX.Angle(N.Vector3.Normalize(MathX.Flat(MathX.Forward(rover.Body.InParentRotation))), heading)));
        for (int i = 0; i < 40; i++)
        {
            rover.Flight.Input = PilotInput.LetGo;
            yield return 0;
        }
        _impacts.Clear();
        // A crawl is a speed (3 m/s), not a share of the stick: 0.15 of Hover Mode's 50 m/s was 7.5 m/s, and let go at the
        // middle the rover eased to a stop well up the far side.
        var crawl = PilotInput.Hands(new Vector3(0f, 0f, -3f / rover.Stats.TopSpeed));
        float Pitch() => Units.Degrees(MathF.Asin(Math.Clamp(MathX.Forward(rover.Body.InParentRotation).Y, -1f, 1f)));

        // In, until the hole's middle is under it, then hands off: it stops at the bottom.
        int ticks = 0;
        for (; ticks < 900 && rover.Body.InParentPosition.X < centre.X; ticks++)
        {
            rover.Flight.Input = crawl;
            yield return 0;
            run.NoseDown = MathF.Min(run.NoseDown, Pitch());
            Slew();
        }
        for (int i = 0; i < 60; i++)
        {
            rover.Flight.Input = PilotInput.LetGo;
            yield return 0;
            Slew();
            ticks++;
        }
        run.Bottom = centre.Y - rover.Vessel.Hover.GroundRef;
        run.Bottomed = run.Bottom > run.Depth * 0.6f && MathX.Flat(rover.Body.InParentVelocity).Length() < 0.5f;

        // Out over the far rim, from a standstill at the bottom.
        int climbing = 0;
        for (; ticks < 2100 && rover.Body.InParentPosition.X < centre.X + beyond; ticks++, climbing++)
        {
            rover.Flight.Input = crawl;
            yield return 0;
            Slew();
            HoverController hover = rover.Vessel.Hover;
            run.NoseUp = MathF.Max(run.NoseUp, Pitch());
            run.Steepest = MathF.Max(run.Steepest, hover.SteepestAhead);
            if (hover.SlopeRefused) run.Refused++;
            if (climbing > 60) run.Slowest = MathF.Min(run.Slowest, MathX.Flat(rover.Body.InParentVelocity).Length());
        }
        run.Out = rover.Body.InParentPosition.X >= centre.X + beyond;
        run.Seconds = ticks * Dt;
        run.Contacts = _impacts.Count(i => i.Body == rover.Body && i.Other == null);
    }

    /// <summary>What one drive across the lake saw.</summary>
    sealed class LakeRun
    {
        public float Land, Water, LandSpeed, WaterSpeed, WorstWater, ShoreDip, Jolt, LandJolt, WaterJolt, JoltAt, Slew, Wet;
        public bool Across;
        public int Contacts;
    }

    /// <summary>
    /// A hover vessel treats water as it treats the ground: the rover drives off the land onto the lake, across it and
    /// out onto the far shore at a steady 8 m/s, at the same ride height over the water as over the ground, with no dip
    /// or jolt at either shoreline and no slowing. Twice: with the lake's surface to hit, and as on a planet, where the
    /// water is only the world's water field. Then left hands off over the water, and with its generator shot out.
    /// </summary>
    IEnumerable<int> HoverOnWater()
    {
        N.Vector2 lake = SandboxTerrain.LakeCenter;
        float level = SandboxTerrain.LakeLevel;
        var surface = _w.FindChild("LakeSurface", true, false) as StaticBody3D;
        N.Vector3 parked = _w.Rover.Body.InParentPosition;
        float parkedHeading = MathX.Heading(_w.Rover.Body.InParentRotation);
        var runs = new List<(string, LakeRun)>();
        foreach (bool field in new[] { false, true })
        {
            if (surface != null) surface.CollisionLayer = field ? 0u : Layers.Water;
            var run = new LakeRun();
            foreach (int x in AcrossLake(lake, level, run)) yield return x;
            runs.Add((field ? "the world's water field alone (as on a planet)" : "the lake's surface", run));
        }
        if (surface != null) surface.CollisionLayer = Layers.Water;
        foreach (var (what, run) in runs)
        {
            GD.Print($"INFO  across the lake on {what}: engines {run.Land:F3} m over the ground, {run.Water:F3} m over open water (worst {run.WorstWater:F3} off); " +
                     $"{run.LandSpeed:F2} m/s on land, {run.WaterSpeed:F2} m/s on water; shoreline dip {run.ShoreDip:F2} m, jolt {run.Jolt:F2} m/s in a tick at {run.JoltAt:F2} shore radii (land {run.LandJolt:F2}, water {run.WaterJolt:F2}); slewed {run.Slew:F1}°, {run.Contacts} hull contacts");
            Check(run.Across && MathF.Abs(run.Water - run.Land) < 0.05f && run.WorstWater < 0.1f && run.ShoreDip < 0.25f && run.Jolt <= _w.Rules.Hover.MaxRise * Dt + 0.02f
                  && MathF.Abs(run.WaterSpeed - run.LandSpeed) < 0.03f * run.LandSpeed && run.Wet == 0f && run.Contacts == 0 && run.Slew < 2f,
                $"the hover rover treats water as ground ({what}): driven off the land, across the lake and out on the far shore at a steady {run.LandSpeed:F1} m/s, " +
                $"its engines ride {run.Water:F2} m over the water and {run.Land:F2} m over the ground (within 5 cm; open water within {run.WorstWater * 100f:F0} cm of it), " +
                $"{run.WaterSpeed:F1} m/s on the water (within 3%), no dip at either shore ({run.ShoreDip:F2} m below ride height at worst, under 0.25) and no knock: its climb changes {run.Jolt:F2} m/s in a tick at most there, within the hover's own {_w.Rules.Hover.MaxRise:0} m/s² as over any rise of ground, " +
                $"hull never wet, never touching, turned {run.Slew:F1}° with nobody steering");
        }

        // Left hands off over open water it holds station there; with its generator and capacitors shot out it has no hover and goes
        // into the water.
        Ship rover = _w.Rover;
        rover.Vessel.Place(rover.Body, new N.Vector3(lake.X, level + 1.5f + rover.Body.Shape.FeetBelowOrigin, lake.Y), 0f);
        rover.Binding.Teleport();
        rover.Flight.Input = PilotInput.LetGo;
        for (int i = 0; i < 90; i++) yield return 0;
        N.Vector3 held = rover.Body.InParentPosition;
        float drift = 0f;
        for (int i = 0; i < 120; i++)
        {
            yield return 0;
            drift = MathF.Max(drift, N.Vector3.Distance(rover.Body.InParentPosition, held));
        }
        float hands = rover.Vessel.Hover.Clearance;
        Ship dead = _w.SpawnVessel(SandboxWorld.HoverRover, new N.Vector3(lake.X - 6f, level + 1.5f + rover.Body.Shape.FeetBelowOrigin, lake.Y + 6f), 0f, landed: false);
        dead.Flight.Input = PilotInput.LetGo;
        for (int i = 0; i < 30; i++) yield return 0;
        dead.ShootThrough(FlightPower(dead)); // its generator and capacitors
        bool sank = false;
        int t = 0;
        for (; t < 1200 && !dead.Vessel.Frozen; t++)
        {
            yield return 0;
            sank |= dead.Body.Water.Underwater;
        }
        float bed = _w.GroundTop(dead.Body.InParentPosition.X, dead.Body.InParentPosition.Z);
        float keel = dead.Body.InParentPosition.Y - dead.Body.Shape.FeetBelowOrigin;
        GD.Print($"INFO  unpowered rover on the lake: can hover {dead.Stats.CanLiftOff}, {dead.Body.Water.Fraction:P0} under after {t * Dt:F1} s, " +
                 $"keel {keel - level:+0.00;-0.00} m from the surface and {keel - bed:F2} m over the bed {level - bed:F1} m down, landed {dead.Vessel.Frozen}");
        Check(drift < 0.1f && MathF.Abs(hands - rover.Stats.RideHeight) < 0.05f && !dead.Stats.CanLiftOff && dead.Body.Water.InWater
              && keel > bed - 0.3f && !_w.Physics.Stuck.IsStuck(dead.Body, out _),
            $"left hands off over open water the rover holds station at its ride height ({hands:F2} m, {drift * 100f:F1} cm in 2 s); with its generator shot out " +
            $"it has no hover and goes into the water by its density: {(sank ? $"sinks and rests on the bed {level - bed:F1} m down" : $"floats {dead.Body.Water.Fraction:P0} under")}, never through the bed");
        _w.Remove(dead);
        rover.Vessel.Place(rover.Body, parked, parkedHeading); // back where the scenarios before left it
        rover.Binding.Teleport();
        for (int i = 0; i < 30; i++) yield return 0;
    }

    /// <summary>Drives the rover north across the lake from the land south of it to the land north of it.</summary>
    IEnumerable<int> AcrossLake(N.Vector2 lake, float level, LakeRun run)
    {
        Ship rover = _w.Rover;
        rover.Vessel.Place(rover.Body, _w.Ground(lake.X, lake.Y + 48f) + N.Vector3.UnitY * 3f, 0f); // facing north (-z)
        rover.Binding.Teleport();
        rover.Flight.Input = PilotInput.LetGo;
        for (int i = 0; i < 60; i++) yield return 0;
        _impacts.Clear();
        var drive = PilotInput.Hands(new Vector3(0f, 0f, -8f / rover.Stats.TopSpeed));
        float ride = rover.Stats.RideHeight;
        N.Vector3 heading = N.Vector3.Normalize(MathX.Flat(MathX.Forward(rover.Body.InParentRotation)));
        float landSum = 0f, waterSum = 0f, landV = 0f, waterV = 0f, lastVy = rover.Body.InParentVelocity.Y;
        int landN = 0, waterN = 0;
        for (int t = 0; t < 1800 && rover.Body.InParentPosition.Z > lake.Y - 34f; t++)
        {
            rover.Flight.Input = drive;
            yield return 0;
            Body b = rover.Body;
            HoverController h = rover.Vessel.Hover;
            float reach = SandboxTerrain.LakeReach(b.InParentPosition.X, b.InParentPosition.Z), vy = b.InParentVelocity.Y;
            run.Wet = MathF.Max(run.Wet, b.Water.Fraction);
            run.Slew = MathF.Max(run.Slew, Units.Degrees(MathX.Angle(N.Vector3.Normalize(MathX.Flat(MathX.Forward(b.InParentRotation))), heading)));
            if (b.InParentPosition.Z > lake.Y + 38f) { lastVy = vy; continue; } // getting up to speed
            float jolt = MathF.Abs(vy - lastVy);
            lastVy = vy;
            if (reach > 1.5f && b.InParentPosition.Z > lake.Y)
            {
                // The ground south of the beach: the ride height and speed to match.
                landSum += h.Clearance;
                landV += MathX.Flat(b.InParentVelocity).Length();
                landN++;
                run.LandJolt = MathF.Max(run.LandJolt, jolt);
            }
            else if (reach < 0.6f)
            {
                waterSum += h.Clearance;
                waterV += MathX.Flat(b.InParentVelocity).Length();
                waterN++;
                run.WorstWater = MathF.Max(run.WorstWater, MathF.Abs(h.Clearance - ride));
                run.WaterJolt = MathF.Max(run.WaterJolt, jolt);
            }
            else
            {
                run.ShoreDip = MathF.Max(run.ShoreDip, ride - h.Clearance);
                if (jolt > run.Jolt) (run.Jolt, run.JoltAt) = (jolt, reach);
            }
        }
        rover.Flight.Input = PilotInput.LetGo;
        run.Land = landSum / Math.Max(1, landN);
        run.Water = waterSum / Math.Max(1, waterN);
        run.LandSpeed = landV / Math.Max(1, landN);
        run.WaterSpeed = waterV / Math.Max(1, waterN);
        run.Across = landN > 30 && waterN > 60 && rover.Body.InParentPosition.Z <= lake.Y - 34f;
        run.Contacts = _impacts.Count(i => i.Body == rover.Body && i.Other == null);
        for (int i = 0; i < 30; i++) yield return 0;
    }

    /// <summary>
    /// The hover cushion is a damped spring, vertical only: dropped from 1.5× its ride height and knocked up as off a bump,
    /// the rover gives, bobs once or twice and settles at its ride height; and nothing it does ever rolls or flips it.
    /// Through a hard landing, the lane's bumps, trench and pit at full speed, knocks from the side and a drive off the
    /// bank, its tilt never goes past what its ground following asks (the plane under it within the slope limit, level
    /// in the air) and it is never upside down.
    /// </summary>
    IEnumerable<int> HoverCushion()
    {
        Ship rover = _w.Rover;
        Body b = rover.Body;
        HoverController hover = rover.Vessel.Hover;
        float ride = rover.Stats.RideHeight, feet = b.Shape.FeetBelowOrigin;
        N.Vector3 parked = b.InParentPosition;
        float parkedHeading = MathX.Heading(b.InParentRotation);
        N.Vector2 lake = SandboxTerrain.LakeCenter;

        // The spring, on open water (dead flat): dropped from 1.5× ride height, then knocked up 2.5 m/s as a bump does.
        var bobs = new List<(string, Bob)>();
        foreach (var (what, lift, knock) in new[] { ("dropped from 1.5× ride height", 0.5f * ride, 0f), ("knocked up 2.5 m/s as off a bump", 0f, 2.5f) })
        {
            rover.Vessel.Place(b, new N.Vector3(lake.X, SandboxTerrain.LakeLevel + ride + feet, lake.Y), 0f);
            rover.Binding.Teleport();
            rover.Flight.Input = PilotInput.LetGo;
            for (int i = 0; i < 150; i++) yield return 0;
            b.InParentPosition.Y += lift;
            b.InParentVelocity = new N.Vector3(0f, knock, 0f);
            rover.Binding.Teleport();
            var series = new List<float>();
            for (int i = 0; i < 300; i++)
            {
                yield return 0;
                series.Add(hover.Clearance - ride);
            }
            bobs.Add((what, Bob.Of(series)));
        }
        foreach (var (what, bob) in bobs)
        {
            GD.Print($"INFO  cushion, {what}: overshoot {bob.Overshoot:F2} m past ride height, {bob.Bobs} bobs over 3 cm, settled within 3 cm in {bob.Settle:F2} s, off {bob.Final * 100f:F1} cm at the end");
            Check(bob.Overshoot > 0.03f && bob.Bobs <= 3 && bob.Settle < 3f && MathF.Abs(bob.Final) < 0.02f,
                $"the hover rover rides a cushion ({what}): it gives and bounces {bob.Overshoot:F2} m past its ride height, bobs {bob.Bobs} times and settles within 3 cm in {bob.Settle:F2} s, " +
                $"{MathF.Abs(bob.Final) * 100f:F1} cm off ride height after");
        }

        // No roll, no flip: tilt never past what ground following asks.
        var watch = new TiltWatch();
        void Watch()
        {
            float ask = hover.Clearance < ride * 2.5f ? MathF.Min(Units.Degrees(MathX.Angle(hover.Attitude, N.Vector3.UnitY)), _w.Rules.Hover.MaxSlope) : 0f;
            watch.Tick(Units.Degrees(MathX.Angle(MathX.Up(b.InParentRotation), N.Vector3.UnitY)), ask, MathX.Up(b.InParentRotation).Y);
        }
        float laneZ = SandboxTerrain.LaneZ;
        // A hard landing from 2× ride height above its cushion, on the lane's rolling ground.
        rover.Vessel.Place(b, _w.Ground(-40f, laneZ) + N.Vector3.UnitY * (feet + 3f * ride), -MathF.PI / 2f);
        rover.Binding.Teleport();
        rover.Flight.Input = PilotInput.LetGo;
        for (int i = 0; i < 180; i++) { yield return 0; Watch(); }
        // Down the lane flat out: its rolls, the dug pit's ramps and the trench.
        for (int t = 0; t < 600 && b.InParentPosition.X < 12f; t++)
        {
            rover.Flight.Input = PilotInput.Hands(new Vector3(0f, 0f, -1f));
            yield return 0;
            Watch();
        }
        rover.Flight.Input = PilotInput.LetGo;
        // Knocked from the side, at rest and moving: 10 m/s across it, three times.
        for (int k = 0; k < 3; k++)
        {
            for (int i = 0; i < 60; i++) { yield return 0; Watch(); }
            N.Vector3 side = MathX.Rotate(b.InParentRotation, N.Vector3.UnitX);
            b.InParentVelocity += MathX.Flat(side) * (k == 1 ? -10f : 10f) + N.Vector3.UnitY * 2f;
            for (int i = 0; i < 60; i++) { yield return 0; Watch(); }
        }
        // Off the bank's 13 m ledge onto the slope and basin below, at 10 m/s.
        rover.Vessel.Place(b, _w.Ground(38f, -30f) + N.Vector3.UnitY * (feet + ride), -MathF.PI / 2f);
        rover.Binding.Teleport();
        for (int i = 0; i < 60; i++) { yield return 0; Watch(); }
        for (int t = 0; t < 360 && b.InParentPosition.X < 66f; t++)
        {
            rover.Flight.Input = PilotInput.Hands(new Vector3(0f, 0f, -10f / rover.Stats.TopSpeed));
            yield return 0;
            Watch();
        }
        rover.Flight.Input = PilotInput.LetGo;
        for (int i = 0; i < 120; i++) { yield return 0; Watch(); }
        GD.Print($"INFO  cushion, no roll: tilt {watch.Most:F1}° at most (ground following asked {watch.MostAsk:F1}°), never more than {watch.Excess:F2}° past the ask, lowest up {watch.LowestUp:F2}, reached x {b.InParentPosition.X:F0} off the bank");
        Check(watch.Excess < 2f && watch.LowestUp > 0.5f && b.InParentPosition.X > 56f,
            $"no bounce rolls or flips a hover vessel: through a hard landing, the lane flat out, side knocks and a drive off the bank its tilt is never more than {watch.Excess:F2}° past " +
            $"what ground following asks (at most {watch.Most:F0}°, asked {watch.MostAsk:F0}°), never upside down");

        rover.Vessel.Place(b, parked, parkedHeading);
        rover.Binding.Teleport();
        for (int i = 0; i < 30; i++) yield return 0;
    }

    /// <summary>Tilt against what ground following asked over the last 2 s (it tips toward the ask, so never past the most it asked lately).</summary>
    sealed class TiltWatch
    {
        readonly Queue<float> _asks = new();
        public float Most, MostAsk, Excess = float.NegativeInfinity, LowestUp = 1f;

        public void Tick(float tilt, float ask, float upY)
        {
            _asks.Enqueue(ask);
            if (_asks.Count > 120) _asks.Dequeue();
            Most = MathF.Max(Most, tilt);
            MostAsk = MathF.Max(MostAsk, ask);
            Excess = MathF.Max(Excess, tilt - _asks.Max());
            LowestUp = MathF.Min(LowestUp, upY);
        }
    }

    /// <summary>A cushion's response from a height-off-ride series (one sample a tick): overshoot, bobs and settle time.</summary>
    sealed class Bob
    {
        public float Overshoot, Settle, Final;
        public int Bobs;

        public static Bob Of(List<float> dev)
        {
            const float Band = 0.03f;
            var bob = new Bob { Final = dev[^1] };
            // The first swing's side: where it was let go (or where the knock sends it).
            float first = dev.First(d => MathF.Abs(d) > Band);
            int last = 0, side = 0;
            for (int i = 0; i < dev.Count; i++)
            {
                if (MathF.Abs(dev[i]) > Band) last = i;
                if (MathF.Sign(dev[i]) == -MathF.Sign(first)) bob.Overshoot = MathF.Max(bob.Overshoot, MathF.Abs(dev[i]));
                int s = dev[i] > Band ? 1 : dev[i] < -Band ? -1 : 0;
                if (s != 0 && s != side) { bob.Bobs++; side = s; }
            }
            bob.Settle = (last + 1) * Dt;
            return bob;
        }
    }

    IEnumerable<int> GearOnUnevenGround()
    {
        // Uneven ground near the field where every one of the Shuttle's telescoping legs can reach
        // its own: the hull comes to rest on its lowest point, so each pad's ground must lie within
        // its leg's reach of its hip over that, and no two pads' ground agree.
        Ship ship = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(-42f, 200f, -8f), 0f, landed: false);
        LandingGear gear = ship.Vessel.Gear;
        GearLeg[] legs = Enumerable.Range(0, gear.Count).Select(gear.Leg).ToArray();
        float At(N.Vector2 c, GearLeg l) => _w.Ground(c.X + l.Hip.X, c.Y + l.Hip.Z).Y;
        var site = new N.Vector2(-42f, -8f);
        float best = float.MaxValue;
        for (float dx = -40f; dx <= 40f; dx += 2f)
            for (float dz = -40f; dz <= 40f; dz += 2f)
            {
                var c = new N.Vector2(-42f + dx, -8f + dz);
                float low = legs.Min(l => At(c, l)), high = legs.Max(l => At(c, l));
                float hip = high + ship.Body.Shape.FeetBelowOrigin + legs[0].Hip.Y; // the hull resting on the highest ground under it
                bool reach = legs.All(l => hip - At(c, l) < l.Length - 0.1f) && high < hip - 0.1f;
                float miss = MathF.Abs(high - low - 0.6f); // about 0.6 m between the pads' grounds
                if (reach && miss < best) (best, site) = (miss, c);
            }
        ship.Vessel.Place(ship.Body, _w.Ground(site.X, site.Y) + N.Vector3.UnitY * 9f, 0f);
        ship.Binding.Teleport();
        int landed = _landed;
        int want = gear.Count;
        bool cameOut = false, letGo = false;
        for (int t = 0; t < 900 && _landed == landed; t++)
        {
            // Ease down at 3.5 m/s until every foot is on its ground, or the hull rests (on sloping ground it can
            // rest on an edge without standing on a floor: attached and no longer sinking), then let go for good.
            letGo |= Enumerable.Range(0, gear.Count).Count(gear.Touching) == want || ship.Body.OnFloor
                     || t > 30 && gear.Attached && MathF.Abs(ship.Body.InParentVelocity.Y) < 0.05f;
            ship.Flight.Input = letGo ? PilotInput.LetGo : PilotInput.Hands(new Vector3(0f, -0.05f, 0f));
            yield return 0;
            cameOut |= gear.Deployed;
        }
        gear.Probe(_w.Physics, ship.Body);
        float worstFoot = 0f, shortest = float.MaxValue, longest = 0f;
        float minGround = float.MaxValue, maxGround = float.MinValue;
        int standing = 0;
        for (int i = 0; i < gear.Count; i++)
        {
            if (!gear.Touching(i)) continue;
            standing++;
            // Each telescoping leg reaches its own ground: its foot is on it, whatever the others stand on.
            float foot = ship.Body.InParentPoint(gear.Leg(i).Hip).Y - gear.Reach(i) - gear.FootGround[i].Y;
            worstFoot = MathF.Max(worstFoot, MathF.Abs(foot));
            shortest = MathF.Min(shortest, gear.Reach(i));
            longest = MathF.Max(longest, gear.Reach(i));
            minGround = MathF.Min(minGround, gear.FootGround[i].Y);
            maxGround = MathF.Max(maxGround, gear.FootGround[i].Y);
        }
        Check(_landed > landed && cameOut && ship.Vessel.Frozen && gear.Attached && standing >= 2 && worstFoot < 0.25f
              && maxGround - minGround > 0.3f && longest - shortest > 0.3f && !_w.Physics.Stuck.IsStuck(ship.Body, out _),
            $"landing gear on uneven ground: it comes out by itself, and {standing} of {gear.Count} telescoping legs reach their own ground, " +
            $"{maxGround - minGround:F1} m uneven, out {shortest:F2} to {longest:F2} m, every foot within {worstFoot * 100f:F0} cm of it; attached, it raises Landed and stops simulating" +
            (ship.Vessel.Frozen ? "" : $" (not landed: came out {cameOut}, attached {gear.Attached}, hull on a floor {ship.Body.OnFloor}, let go {letGo}, {ship.Body.InParentVelocity.Length():F2} m/s)"));

        // And it goes in again by itself as the craft climbs away: there is no button.
        int climb = 0;
        for (; climb < 900 && gear.Extension > 0f; climb++)
        {
            ship.Flight.Input = PilotInput.Hands(new Vector3(0f, 1f, -1f));
            yield return 0;
        }
        Check(gear.Extension == 0f && !gear.Down && !gear.Contact,
            $"climbing away, the gear goes in by itself: in after {climb * Dt:F1} s, {gear.FootAltitude:F0} m up at {ship.Body.InParentVelocity.Length():F0} m/s");
        _w.Remove(ship);
        yield return 0;
    }

    // ==== Wind: bases, parked vessels, capital ships ============================================

    /// <summary>
    /// The wind rules, in a hurricane, in a fresh world of its own (so nothing else on the map is
    /// blown about): a base never moves; a Corsair landed on it feels no wind and stays put on it
    /// (one landed on the bare ground beside it does feel the wind); a capital ship flying on its
    /// autopilot is pushed by its own mass, and the Corsair landed on its deck and a rover docked to
    /// it ride along without a push of their own; once the Corsair lifts off, the wind has it again.
    /// </summary>
    IEnumerable<int> WindRules()
    {
        var view = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(2, 2) };
        AddChild(view);
        var w = new SandboxWorld { Visuals = false, Populate = false };
        view.AddChild(w);
        w.Weather.Calm = true;
        var lifted = new List<Body>();
        w.Physics.LiftedOff += lifted.Add;
        for (int i = 0; i < 3; i++) yield return 0;

        // A base on the landing field, a Shuttle landed on it and another on the bare ground beside it.
        Ship pad = w.SpawnBase("pad.gbp", w.Ground(0f, 0f), 0f);
        Ship onPad = w.SpawnLandedAt(SandboxWorld.Shuttle, pad.Body.InParentPoint(new N.Vector3(0f, 0.5f, 0f)), 0f);
        Ship onGround = w.SpawnLanded(SandboxWorld.Shuttle, new N.Vector2(0f, -28f), 0f);

        // A capital ship flying on at 4 m/s with nobody at the controls (its autopilot holds course).
        Ship tender = w.SpawnVessel("tender.gbp", new N.Vector3(50f, 110f, 30f), 0f, landed: false);
        tender.Body.InParentVelocity = MathX.Forward(tender.Body.InParentRotation) * 4f;
        tender.Flight.Input = PilotInput.Autopilot;
        for (int i = 0; i < 3; i++) yield return 0;
        // A Shuttle landed on its deck, and a hover rover docked to it.
        Ship onDeck = w.SpawnLandedAt(SandboxWorld.Shuttle, tender.Body.InParentPoint(new N.Vector3(0f, 0.5f, 6f)), 0f);
        Ship docked = w.SpawnVessel(SandboxWorld.HoverRover, tender.Body.InParentPoint(new N.Vector3(-4f, 4f, -9f)), 0f, landed: false);
        docked.Vessel.Place(docked.Body, tender.Body.InParentPoint(new N.Vector3(-4f, 0.55f + docked.Body.Shape.FeetBelowOrigin, -9f)), 0f);
        docked.Vessel.Dock(w.Physics, docked.Body, tender.Body);
        docked.Binding.Teleport();
        for (int i = 0; i < 5; i++) yield return 0;

        bool parked = onPad.Body.ParkedOn == pad.Body && onDeck.Body.ParkedOn == tender.Body && docked.Body.ParkedOn == tender.Body
                      && onGround.Body.ParkedOn == null;
        N.Vector3 padAt = pad.Body.InParentPosition;
        N.Quaternion padRot = pad.Body.InParentRotation;
        N.Vector3 onPadAt = onPad.Body.InParentPosition;
        N.Vector3 deckLocal = tender.Body.InParentToLocal(onDeck.Body.InParentPosition), dockLocal = tender.Body.InParentToLocal(docked.Body.InParentPosition);
        N.Quaternion deckTurn = N.Quaternion.Conjugate(tender.Body.InParentRotation) * onDeck.Body.InParentRotation;
        N.Vector3 tenderV0 = tender.Body.InParentVelocity;

        w.Weather.Calm = false;
        w.Weather.Sim.Snap(WeatherKind.Hurricane);
        float sheltered = 0f, onGroundPush = 0f, padMoved = 0f, onPadMoved = 0f, deckSlip = 0f, deckTurned = 0f, dockSlip = 0f;
        float tenderPush = 0f, worstFormula = 0f;
        N.Vector3 integrated = N.Vector3.Zero;
        bool stayedParked = true;
        int ticks = 180;
        for (int t = 0; t < ticks; t++)
        {
            yield return 0;
            foreach (Body b in new[] { pad.Body, onPad.Body, onDeck.Body, docked.Body })
                sheltered = MathF.Max(sheltered, b.LastForce(ForceKind.Weather).Length());
            onGroundPush = MathF.Max(onGroundPush, onGround.Body.LastForce(ForceKind.Weather).Length());
            padMoved = MathF.Max(padMoved, N.Vector3.Distance(pad.Body.InParentPosition, padAt) + (pad.Body.InParentRotation == padRot ? 0f : 1f));
            onPadMoved = MathF.Max(onPadMoved, N.Vector3.Distance(onPad.Body.InParentPosition, onPadAt));
            deckSlip = MathF.Max(deckSlip, N.Vector3.Distance(tender.Body.InParentToLocal(onDeck.Body.InParentPosition), deckLocal));
            deckTurned = MathF.Max(deckTurned, AngleBetween(N.Quaternion.Conjugate(tender.Body.InParentRotation) * onDeck.Body.InParentRotation, deckTurn));
            dockSlip = MathF.Max(dockSlip, N.Vector3.Distance(tender.Body.InParentToLocal(docked.Body.InParentPosition), dockLocal));
            stayedParked &= onPad.Body.ParkedOn == pad.Body && onDeck.Body.ParkedOn == tender.Body && docked.Body.ParkedOn == tender.Body;

            // The capital ship's own push: wind drag on its drag area, ½ρ·CdA·|w|·w, and it alone changes its course.
            N.Vector3 push = tender.Body.LastForce(ForceKind.Weather);
            N.Vector3 wind = w.Weather.Sim.WindAt(tender.Body.InParentPosition.ToGodot()).ToNumerics();
            N.Vector3 drag = 0.5f * ForceModule.AirDensity * tender.Body.DragArea * wind.Length() * wind;
            worstFormula = MathF.Max(worstFormula, N.Vector3.Distance(push, drag) / MathF.Max(1f, drag.Length()));
            tenderPush = MathF.Max(tenderPush, push.Length());
            integrated += push / tender.Body.Mass * Dt;
        }
        N.Vector3 gained = tender.Body.InParentVelocity - tenderV0;
        float pushedError = N.Vector3.Distance(gained, integrated) / MathF.Max(1e-3f, integrated.Length());
        Check(parked && stayedParked && sheltered == 0f && padMoved == 0f && onPadMoved < 1e-4f && onGroundPush > 1000f,
            $"a {w.Weather.Sim.WindAt(pad.Body.InParentPosition.ToGodot()).Length():F0} m/s hurricane never moves a base (0 N on it, not a hair in {ticks * Dt:F0} s), " +
            $"and a Corsair landed on it is parked there: no wind force at all, {onPadMoved * 1000f:F2} mm moved; the same Corsair landed on the bare ground beside it takes up to {onGroundPush / 1000f:F1} kN");
        Check(stayedParked && sheltered == 0f && deckSlip < 1e-3f && deckTurned < 0.01f && dockSlip < 1e-3f && gained.Length() > 0.5f,
            $"a Corsair landed on a capital ship's deck and a rover docked to it feel no wind of their own and ride along as the ship is pushed: " +
            $"{deckSlip * 1000f:F2} mm and {deckTurned:F4}° off their spot on the deck (rover {dockSlip * 1000f:F2} mm) while the ship goes from {tenderV0.Length():F1} to {tender.Body.InParentVelocity.Length():F1} m/s");
        Check(tenderPush > 10_000f && worstFormula < 0.02f && pushedError < 0.01f,
            $"the capital ship itself is pushed, at its mass: up to {tenderPush / 1000f:F0} kN of ½ρ·CdA·|w|·w on its {tender.Body.DragArea:F0} m² (formula off by at most {worstFormula:P1}) " +
            $"is {tenderPush / tender.Body.Mass:F2} m/s² on its {tender.Body.Mass / 1000f:F0} t; its course changed by {gained.Length():F2} m/s, exactly the push over its mass (off by {pushedError:P2})");

        // A chain: a rover parked on the Shuttle that is itself parked on the deck. It rides the ship
        // with the Shuttle, and the ship's thrust carries all three (one way only: nothing loops back).
        Ship onShuttle = w.SpawnVessel(SandboxWorld.HoverRover, onDeck.Body.InParentPosition + N.Vector3.UnitY * 8f, 0f, landed: false);
        float shuttleTop = onDeck.Body.Shape.Height - onDeck.Body.Shape.FeetBelowOrigin;
        onShuttle.Vessel.Place(onShuttle.Body, onDeck.Body.InParentPoint(new N.Vector3(0f, shuttleTop + onShuttle.Body.Shape.FeetBelowOrigin + 0.05f, 0f)), MathX.Heading(onDeck.Body.InParentRotation));
        onShuttle.Vessel.Dock(w.Physics, onShuttle.Body, onDeck.Body);
        onShuttle.Binding.Teleport();
        N.Vector3 chainLocal = onDeck.Body.InParentToLocal(onShuttle.Body.InParentPosition);
        bool loops = w.Physics.Park(tender.Body, onShuttle.Body) || w.Physics.Park(onDeck.Body, onShuttle.Body) || tender.Body.ParkedOn != null;
        float chainSlip = 0f;
        N.Vector3 tenderStart = tender.Body.InParentPosition;
        for (int t = 0; t < 60; t++)
        {
            yield return 0;
            chainSlip = MathF.Max(chainSlip, N.Vector3.Distance(onDeck.Body.InParentToLocal(onShuttle.Body.InParentPosition), chainLocal));
        }
        float load = onDeck.Body.Mass + docked.Body.Mass + onShuttle.Body.Mass;
        float statsMass = tender.Flight.Stats.Mass, own = HandlingModel.Mass(tender.Spec);
        Check(onShuttle.Body.ParkedOn == onDeck.Body && onDeck.Body.ParkedOn == tender.Body && chainSlip < 1e-3f && !loops
              && N.Vector3.Distance(tender.Body.InParentPosition, tenderStart) > 0.5f,
            $"chains carry down: a rover parked on the Shuttle parked on the deck rides the ship with it ({chainSlip * 1000f:F2} mm off its spot as the ship goes " +
            $"{N.Vector3.Distance(tender.Body.InParentPosition, tenderStart):F1} m), and parking is one way: the ship can't park on what it carries");
        Check(MathF.Abs(tender.Body.Carried - load) < 1f && MathF.Abs(onDeck.Body.Carried - onShuttle.Body.Mass) < 1f
              && MathF.Abs(statsMass - own - Units.Tonnes(load)) < 0.01f,
            $"a parked craft's mass is its host's to move: the ship carries {Units.Tonnes(tender.Body.Carried):F1} t (the Shuttle, the rover on it and the docked rover), " +
            $"and its handling model flies {statsMass:F1} t ({own:F1} t of its own)");

        // The Shuttle on the deck lifts off: the moment it leaves its host the wind has it again, and
        // it takes the rover parked on it along.
        float before = onDeck.Body.LastForce(ForceKind.Weather).Length();
        float liftedPush = 0f, rose = 0f;
        for (int t = 0; t < 60; t++)
        {
            onDeck.Flight.Input = PilotInput.Hands(new Vector3(0f, 1f, 0f));
            yield return 0;
            liftedPush = onDeck.Body.LastForce(ForceKind.Weather).Length();
            rose = tender.Body.InParentToLocal(onDeck.Body.InParentPosition).Y - deckLocal.Y;
        }
        Check(before == 0f && lifted.Contains(onDeck.Body) && onDeck.Body.ParkedOn == null && liftedPush > 500f && rose > 1f,
            $"once the Shuttle lifts off the deck ({rose:F1} m up off it) it is no longer parked, and the wind pushes it again: {liftedPush / 1000f:F1} kN");
        float carriedSlip = N.Vector3.Distance(onDeck.Body.InParentToLocal(onShuttle.Body.InParentPosition), chainLocal);
        Check(onShuttle.Body.ParkedOn == onDeck.Body && carriedSlip < 1e-3f && MathF.Abs(tender.Body.Carried - docked.Body.Mass) < 1f,
            $"moving under its own power unparked it from the ship, and it took the rover on it along ({carriedSlip * 1000f:F2} mm off its spot); the ship now carries {Units.Tonnes(tender.Body.Carried):F1} t");

        view.GetParent().RemoveChild(view);
        view.QueueFree();
        yield return 0;
    }

    // ==== Water: a volume, not a surface ========================================================

    /// <summary>
    /// The lake in the basin, through the shared force path: an ore crate sinks to the bed and a
    /// supply crate floats; the player walks in, swims across and out the far side, dives 10 m and
    /// surfaces; a Corsair that loses its power sinks and settles on the bed without tunnelling; a
    /// powered one is flown under water, slowly, and holds its depth hands off; and the stuck guard
    /// never mistakes any of it for being stuck. (Hover vessels on water: <see cref="HoverOnWater"/>.)
    /// </summary>
    IEnumerable<int> WaterVolume()
    {
        N.Vector2 lake = SandboxTerrain.LakeCenter;
        float level = SandboxTerrain.LakeLevel;
        var source = (SandboxTerrain)_w.Store.Source;
        var watched = new List<Body>();
        var streaks = new Dictionary<Body, int>();
        var tally = new StuckTally();
        int rescuesBefore = _rescues.Count;
        void Watching(string when)
        {
            Watch(watched, streaks, when, tally);
        }

        // Crates: an ore crate denser than water, a supply crate lighter, dropped in off to one side.
        Crate light = Crate.Spawn(_w, new N.Vector3(lake.X + 6f, level + 1f, lake.Y - 3f), 1);
        Crate heavy = Crate.Spawn(_w, new N.Vector3(lake.X + 6f, level + 1f, lake.Y + 3f), 2, "ore");
        watched.Add(light.Body);
        watched.Add(heavy.Body);

        // The player walks in from the southern beach, swims north across the lake and out on the far side.
        Player p = _w.Player;
        watched.Add(p.Body);
        float beachZ = lake.Y + SandboxTerrain.LakeRadiusZ * 1.18f, farZ = lake.Y - SandboxTerrain.LakeRadiusZ * 1.1f;
        p.PlaceOutside(_w.Ground(lake.X - 4f, beachZ) + N.Vector3.UnitY * 0.05f);
        p.Yaw = 0f; // north
        p.Pitch = 0f;
        for (int i = 0; i < 10; i++) yield return 0;
        bool swam = false, walkedOut = false, crateSettled = false;
        float deepest = 0f, swimSpeed = 0f;
        int calm = 0, ticks = 0;
        while (ticks++ < 3000 && !(walkedOut && crateSettled))
        {
            p.Legs.Move = walkedOut ? N.Vector2.Zero : new N.Vector2(0f, -1f);
            yield return 0;
            Watching("swimming across");
            WaterState wet = p.Body.Water;
            if (p.Legs.Swimming)
            {
                swam = true;
                deepest = MathF.Max(deepest, wet.Fraction);
                if (MathF.Abs(p.Body.InParentPosition.Z - lake.Y) < 6f) swimSpeed = MathF.Max(swimSpeed, MathX.Flat(p.Body.InParentVelocity).Length());
            }
            walkedOut |= swam && p.Body.InParentPosition.Z < farZ && wet.Fraction == 0f && p.Body.OnFloor;
            bool still = light.Body.InParentVelocity.Length() < 0.03f && heavy.Body.InParentVelocity.Length() < 0.03f;
            calm = still ? calm + 1 : 0;
            crateSettled = calm > 30;
        }
        p.Legs.Move = N.Vector2.Zero;
        Check(swam && walkedOut && deepest < 1f && swimSpeed > 1.8f && swimSpeed < _w.Rules.Water.SwimSpeed + 0.2f,
            $"the player walks into the lake, swims across it ({swimSpeed:F1} m/s mid-lake, at most {deepest:P0} of them under: head above water) and walks out on the far shore " +
            $"({ticks * Dt:F0} s beach to beach)");

        float bed = source.SurfaceHeight(heavy.Body.InParentPosition.X, heavy.Body.InParentPosition.Z);
        float floatAt = light.Body.InParentCenterOfMass.Y, sunkAt = heavy.Body.InParentCenterOfMass.Y;
        float half = light.Kind.Size * 0.5f, share = light.Kind.Density / _w.Rules.Water.Density;
        float floatsAt = level - half + share * light.Kind.Size; // its centre, with that share of it under
        Check(crateSettled && MathF.Abs(floatAt - floatsAt) < 0.12f && MathF.Abs(light.Body.Water.Fraction - share) < 0.1f
              && MathF.Abs(sunkAt - (bed + half)) < 0.25f && heavy.Body.Water.Underwater,
            $"water buoys crates by their density in data: the {light.Kind.Density:F0} kg/m³ supply crate floats {light.Body.Water.Fraction:P0} under (it should be {share:P0}), its centre {floatAt - level:+0.00;-0.00} m from the surface; " +
            $"the {heavy.Kind.Density:F0} kg/m³ ore crate sinks {level - sunkAt:F1} m to the bed and rests on it ({sunkAt - bed:F2} m centre above the bed)");

        // Dive 10 m in the middle of the lake, then come back up.
        p.PlaceOutside(new N.Vector3(lake.X - 4f, level - 1.5f, lake.Y));
        for (int i = 0; i < 90; i++)
        {
            yield return 0;
            Watching("floating");
        }
        bool floating = p.Legs.Swimming && !p.Underwater && p.Body.Water.Fraction > 0.6f;
        float floatShare = p.Body.Water.Fraction;
        float feetDepth = 0f;
        bool underFlag = false;
        int down = 0;
        while (down++ < 900 && feetDepth < 10f)
        {
            p.Legs.Vertical = -1f;
            yield return 0;
            Watching("diving");
            feetDepth = MathF.Max(feetDepth, level - p.Body.InParentPosition.Y);
            underFlag |= p.Underwater;
        }
        bool stillUnder = p.Underwater;
        int up = 0;
        while (up++ < 900 && p.Underwater)
        {
            p.Legs.Vertical = 1f;
            yield return 0;
            Watching("surfacing");
        }
        p.Legs.Vertical = 0f;
        for (int i = 0; i < 30; i++)
        {
            yield return 0;
            Watching("surfaced");
        }
        Check(floating && feetDepth >= 10f && underFlag && stillUnder && !p.Underwater && p.Legs.Swimming,
            $"left alone the player floats with {floatShare:P0} of them under and their head out; Ctrl dives them {feetDepth:F1} m down in {down * Dt:F1} s " +
            $"(under water: the vitals flag says the suit is on its own oxygen) and Space brings them back up in {up * Dt:F1} s, head out again");

        // A Corsair over the lake loses its generators and capacitors (all it has that can fly it, StructureStats.PoweredForFlight): no
        // power, it falls in, sinks and settles on the bed.
        Ship sinker = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(lake.X, level + 8f, lake.Y), 0.3f, landed: false);
        sinker.Flight.Input = PilotInput.Autopilot;
        watched.Add(sinker.Body);
        for (int i = 0; i < 20; i++) yield return 0;
        sinker.ShootThrough(FlightPower(sinker));
        int landedBefore = _landed;
        float lowestKeel = float.PositiveInfinity, sinkSpeed = 0f;
        bool wentUnder = false;
        for (int t = 0; t < 2400 && _landed == landedBefore; t++)
        {
            yield return 0;
            Watching("sinking");
            Body b = sinker.Body;
            wentUnder |= b.Water.Underwater;
            if (b.Water.Underwater) sinkSpeed = MathF.Max(sinkSpeed, -b.InParentVelocity.Y);
            float keel = b.InParentPosition.Y - b.Shape.FeetBelowOrigin;
            lowestKeel = MathF.Min(lowestKeel, keel - source.SurfaceHeight(b.InParentPosition.X, b.InParentPosition.Z));
        }
        float restsAt = sinker.Body.InParentPosition.Y - source.SurfaceHeight(sinker.Body.InParentPosition.X, sinker.Body.InParentPosition.Z);
        // The Shuttle stands taller than the lake is deep: it goes under, then stands on the bed with its roof out.
        Check(!sinker.Stats.CanLiftOff && wentUnder && sinker.Vessel.Frozen && _landed > landedBefore
              && lowestKeel > -0.3f && !_w.Physics.Stuck.IsStuck(sinker.Body, out _),
            $"a Corsair that loses its generator over the lake falls in and sinks ({sinkSpeed:F1} m/s at most under water, against buoyancy and heavy drag), " +
            $"settles on the bed {level - sinker.Body.InParentPosition.Y:F1} m down on its legs and lands, never through it (its keel never below the bed: lowest {lowestKeel:+0.00;-0.00} m)" +
            $"{(sinker.Vessel.Frozen ? "" : $"; not landed: can lift off {sinker.Stats.CanLiftOff}, under water {sinker.Body.Water.Underwater}, {sinker.Body.InParentVelocity.Length():F2} m/s, keel {sinker.Body.InParentPosition.Y - sinker.Body.Shape.FeetBelowOrigin - source.SurfaceHeight(sinker.Body.InParentPosition.X, sinker.Body.InParentPosition.Z):+0.00;-0.00} m over the bed, which is {level - source.SurfaceHeight(sinker.Body.InParentPosition.X, sinker.Body.InParentPosition.Z):F1} m down")}");
        _w.Remove(sinker);
        watched.Remove(sinker.Body);

        // A powered Corsair is flown down under the surface: it holds its depth hands off, and
        // full ahead it crawls through the drag.
        Ship diver = _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(lake.X, level + 6f, lake.Y), 0f, landed: false);
        watched.Add(diver.Body);
        float descent = 0f;
        int dived = 0;
        // Down till its roof is a metre under (the Shuttle stands over 6 m tall: at a fixed 6 m down its roof broke the surface).
        float roof = (diver.Structure.Bounds().max.Y + 0.5f) * diver.Structure.Grid.CellSize;
        while (dived++ < 900 && diver.Body.InParentPosition.Y > level - roof - 1f)
        {
            diver.Flight.Input = PilotInput.Hands(new Vector3(0f, -1f, 0f));
            yield return 0;
            Watching("flown under");
            if (diver.Body.Water.Underwater) descent = MathF.Max(descent, -diver.Body.InParentVelocity.Y);
        }
        diver.Flight.Input = PilotInput.LetGo;
        for (int i = 0; i < 60; i++)
        {
            yield return 0;
            Watching("holding depth");
        }
        N.Vector3 held = diver.Body.InParentPosition;
        float drift = 0f;
        for (int i = 0; i < 120; i++)
        {
            yield return 0;
            Watching("holding depth");
            drift = MathF.Max(drift, N.Vector3.Distance(diver.Body.InParentPosition, held));
        }
        float crawl = 0f;
        for (int i = 0; i < 90; i++)
        {
            diver.Flight.Input = PilotInput.Hands(new Vector3(0f, 0f, -1f));
            yield return 0;
            Watching("flown under");
            crawl = MathF.Max(crawl, diver.Body.InParentVelocity.Length());
        }
        diver.Flight.Input = PilotInput.LetGo;
        float top = diver.Stats.TopSpeed;
        Check(diver.Body.Water.Underwater && !diver.Vessel.Frozen && drift < 0.1f && crawl > 1f && crawl < 0.15f * top && descent > 0.5f,
            $"a powered Corsair is flown under the water: it goes down at up to {descent:F1} m/s, holds its depth hands off ({drift * 100f:F1} cm in 2 s: its engines carry its weight less its buoyancy), " +
            $"and full ahead the heavy drag holds it to {crawl:F1} m/s (top speed in air {top:F0})");
        _w.Remove(diver);
        watched.Remove(diver.Body);

        int wrongly = _rescues.Skip(rescuesBefore).Count(r => r.Body == p.Body || r.Body == light.Body || r.Body == heavy.Body || r.Body.Kind == BodyKind.Vessel);
        Check(tally.Failures == 0 && wrongly == 0,
            $"nothing in the water is taken for stuck: floating, sunk, diving, swimming, landed on the bed or flown under, {tally.SeenInside} ticks seen inside anything and {wrongly} rescues" +
            (tally.First != null ? $". First failure: {tally.First}" : ""));

        _w.Remove(light);
        _w.Remove(heavy);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    // ==== Tornado ===============================================================================

    /// <summary>What one run of the tornado scenario measured.</summary>
    sealed class FlingRun
    {
        public bool Caught, Released, Landed, Dead, CrateKept;
        public float Peak, LandingSpeed, Raw, Share, CratePeak, CrateDamage, NoFlingShare;
        public int Ticks;

        /// <summary>Every number, exactly, for comparing runs.</summary>
        public string Key =>
            $"{Caught} {Released} {Landed} {Dead} {CrateKept} {Ticks} {Peak:R} {LandingSpeed:R} {Raw:R} {Share:R} {CratePeak:R} {CrateDamage:R} {NoFlingShare:R}";
    }

    /// <summary>The player's health when the tornado catches them: the landing takes what it takes, with nothing held back.</summary>
    const float FlingStartShare = 0.6f;

    /// <summary>
    /// The tornado fling, run twice, each time in a fresh world of its own: its numbers depend on
    /// nothing that ran before (the weather's state, the tick count, what lies on the field), and
    /// the two runs must agree exactly.
    /// </summary>
    IEnumerable<int> TornadoFling()
    {
        var runs = new FlingRun[2];
        for (int r = 0; r < runs.Length; r++)
        {
            var view = new SubViewport { OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(2, 2) };
            AddChild(view);
            var w = new SandboxWorld { Visuals = false };
            view.AddChild(w);
            w.Weather.Calm = true;
            for (int i = 0; i < 3; i++) yield return 0;
            runs[r] = new FlingRun();
            foreach (int x in Fling(w, runs[r])) yield return x;
            view.GetParent().RemoveChild(view); // out of the tree (and its physics space) at once
            view.QueueFree();
            yield return 0;
        }

        FlingRun a = runs[0];
        Check(a.Caught && a.Released && a.Landed && a.Raw > 0f && a.Share <= MathF.Max(0f, FlingStartShare - a.Raw) + 1e-4f,
            $"a tornado catches the player at {FlingStartShare:P0} health, carries them {a.Peak:F0} m up and flings them; the landing at {a.LandingSpeed:F0} m/s costs " +
            $"{a.Raw:P0} of their health in full, leaving {a.Share:P1}{(a.Dead ? " (dead)" : "")}: no floor");
        Check(a.CratePeak > 8f && a.CrateKept && a.CrateDamage >= 0f,
            $"the crate beside them is flung {a.CratePeak:F0} m up too, and is still there when it lands ({a.CrateDamage:P0} damage)");
        Check(MathF.Abs(a.NoFlingShare - a.Share) < 0.05f || a.NoFlingShare < FlingStartShare,
            $"the same fall without a fling hurts the same way, by the one impact rule ({a.NoFlingShare:P0} left)");
        Check(a.Key == runs[1].Key,
            $"two separate fresh worlds, one after the other, run the tornado scenario to identical numbers, bit for bit ({a.Ticks} ticks: " +
            $"{a.Peak:F2} m up, landing at {a.LandingSpeed:F3} m/s, {a.Raw:P2} of their health, the crate {a.CratePeak:F2} m up)");
    }

    /// <summary>One run of the tornado scenario in a world of its own, measured into <paramref name="run"/>.</summary>
    IEnumerable<int> Fling(SandboxWorld w, FlingRun run)
    {
        var impacts = new List<ImpactInfo>();
        w.Physics.Impact += impacts.Add;
        Player p = w.Player;
        var spot = w.Ground(-50f, 12f);
        p.PlaceOutside(spot + N.Vector3.UnitY * 0.05f);
        p.Health.Set(p.Health.Max * FlingStartShare);
        p.Health.RegenDelay = 1e6f; // no healing mid-test: the numbers stay readable
        Crate crate = Crate.Spawn(w, spot + new N.Vector3(3f, 0.45f, 0f), 2);
        w.Weather.Calm = false;
        w.Weather.Sim.Snap(WeatherKind.Clouds);
        for (int i = 0; i < 20; i++) yield return 0;
        // It touches down beside the player heading east, across the middle of the map, so the
        // carry and the fling stay inside the 256 m world.
        Tornado tornado = w.Weather.Sim.SpawnTornado(new Vector3(spot.X - 5f, spot.Y, spot.Z + 1f), new Vector3(spot.X + 60f, spot.Y, spot.Z + 1f));
        tornado.SkipFormation();
        impacts.Clear();

        float peak = spot.Y, cratePeak = spot.Y;
        for (int t = 0; t < 1500 && !run.Landed; t++)
        {
            yield return 0;
            run.Ticks++;
            VortexPhase phase = w.Weather.PhaseOf(p.Body);
            run.Caught |= phase == VortexPhase.Caught;
            if (run.Caught && phase == VortexPhase.Released && !run.Released)
            {
                run.Released = true;
                w.Weather.Sim.ClearTornadoes(); // gone once it has thrown you: no second catch
            }
            peak = MathF.Max(peak, p.Body.InParentPosition.Y);
            cratePeak = MathF.Max(cratePeak, crate.Body.InParentPosition.Y);
            run.Landed = run.Released && p.Body.OnFloor && p.Body.WorldVelocity.Length() < 1f;
        }
        ImpactInfo landing = impacts.Where(x => x.Body == p.Body && x.Point.Y < peak).OrderByDescending(x => x.Speed).FirstOrDefault();
        run.Peak = peak - spot.Y;
        run.LandingSpeed = landing?.Speed ?? 0f;
        run.Raw = landing == null ? 0f : Impacts.Damage(100f, landing.Speed, w.Rules.Contacts, BodyKind.Player) / p.Health.Max;
        run.Share = p.Health.Current / p.Health.Max;
        run.Dead = p.Health.Dead;
        run.CratePeak = cratePeak - spot.Y;
        run.CrateKept = w.Crates.Contains(crate);
        run.CrateDamage = crate.Body.Damage / crate.Body.Integrity;

        // The same fall without a fling has no floor at all.
        p.Health.Set(p.Health.Max * FlingStartShare);
        p.PlaceOutside(spot + N.Vector3.UnitY * (peak - spot.Y));
        for (int t = 0; t < 400 && !(p.Body.OnFloor && p.Body.InParentVelocity.Length() < 1f); t++) yield return 0;
        run.NoFlingShare = p.Health.Current / p.Health.Max;
        w.Weather.Calm = true;
        w.Weather.Sim.ClearTornadoes();
    }

    // ==== Stuck-safety ==========================================================================

    IEnumerable<int> StuckSafety()
    {
        var rng = new Random(1234);
        Ship corsair = _w.Corsair;
        Player p = _w.Player;
        var creature = Creature.Spawn(_w, _w.Ground(10f, -10f) + N.Vector3.UnitY * 0.05f);
        var small = new List<Body> { p.Body, creature.Body };
        small.AddRange(_w.Crates.Select(c => c.Body));
        var counts = new int[6];
        int rescuesBefore = _w.Physics.Stuck.Rescues;
        int structureEdits = 0, terrainEdits = 0;
        var streaks = new Dictionary<Body, int>();
        var tally = new StuckTally();

        for (int op = 0; op < 1000; op++)
        {
            Body target = small[rng.Next(small.Count)];
            int kind = rng.Next(6);
            counts[kind]++;
            N.Vector3 near = new((float)(rng.NextDouble() * 60 - 30), 0, (float)(rng.NextDouble() * 60 - 30));
            switch (kind)
            {
                case 0: // dig under or beside a body
                {
                    N.Vector3 at = target.WorldPosition + new N.Vector3((float)rng.NextDouble() * 2 - 1, -(float)rng.NextDouble() * 1.5f, (float)rng.NextDouble() * 2 - 1);
                    if (_w.Terrain.Dig(TInt3.Floor(at), 1f + (float)rng.NextDouble()).Removed.Count > 0) terrainEdits++;
                    break;
                }
                case 1: // a crater near a body
                {
                    N.Vector3 at = target.WorldPosition + new N.Vector3((float)rng.NextDouble() * 6 - 3, 0f, (float)rng.NextDouble() * 6 - 3);
                    CraterResult r = _w.Terrain.Crater(at, 2f + 4f * (float)rng.NextDouble());
                    if (r.CellsRemoved > 0) { _w.Physics.NotifyChanged(r.Changed); terrainEdits++; }
                    break;
                }
                case 2: // a network correction or teleport puts a body into the ground
                {
                    N.Vector3 g = _w.Ground(near.X, near.Z);
                    Teleport(target, new N.Vector3(near.X, _w.GroundTop(near.X, near.Z) - (float)rng.NextDouble() * 3f, near.Z));
                    break;
                }
                case 3: // a block placed where a body stands, on the Corsair's flank
                {
                    if (PlaceBlockOn(corsair, target, rng)) structureEdits++;
                    break;
                }
                case 4: // a hard landing: thrown at the ground
                {
                    N.Vector3 g = new(near.X, _w.GroundTop(near.X, near.Z) + 4f, near.Z);
                    Teleport(target, g, new N.Vector3(0f, -(20f + 20f * (float)rng.NextDouble()), 0f));
                    break;
                }
                case 5: // a zone load: everything placed back, some of it inside the ground
                {
                    foreach (Body b in small)
                    {
                        float x = (float)(rng.NextDouble() * 60 - 30), z = (float)(rng.NextDouble() * 60 - 30);
                        Teleport(b, new N.Vector3(x, _w.GroundTop(x, z) - (float)rng.NextDouble() * 2f, z), notify: false);
                    }
                    _w.Physics.NotifyZoneLoaded();
                    break;
                }
            }
            // Watch every tick: a body may be seen inside for one tick (the guard needs two in a row
            // before it moves anyone), never for two. Nothing may ever fall out of the world.
            for (int tick = 0; tick < 2; tick++)
            {
                yield return 0;
                Watch(small.Append(_w.Rover.Body), streaks, $"op {op} (kind {kind})", tally);
            }
        }
        for (int tick = 0; tick < 3; tick++)
        {
            yield return 0;
            Watch(small.Append(_w.Rover.Body), streaks, "the end", tally);
        }
        bool clearAtEnd = small.All(b => !_w.Physics.Stuck.IsStuck(b, out _));
        int rescues = _w.Physics.Stuck.Rescues - rescuesBefore;
        Check(tally.Failures == 0 && clearAtEnd && rescues > 200,
            $"after 1000 random edits and impacts ({counts[0]} digs, {counts[1]} craters, {counts[2]} teleports into the ground, {counts[3]} blocks placed on bodies, " +
            $"{counts[4]} hard landings, {counts[5]} zone loads; {terrainEdits} terrain and {structureEdits} structure edits), nothing ends below the terrain or inside a structure: " +
            $"{rescues} rescues, every one within 2 frames (a body was seen inside on {tally.SeenInside} ticks, never two in a row), and none fell out of the world" +
            (tally.First != null ? $". First failure: {tally.First}" : ""));
        _w.Remove(creature);
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 5; i++) yield return 0;
    }

    sealed class StuckTally
    {
        public int Failures, SeenInside;
        public string First;
    }

    /// <summary>One tick of watching: inside one tick is allowed (the guard waits for two), inside two ticks in a row is a failed rescue.</summary>
    void Watch(IEnumerable<Body> bodies, Dictionary<Body, int> streaks, string when, StuckTally tally)
    {
        foreach (Body b in bodies)
        {
            streaks.TryGetValue(b, out int streak);
            string why = null;
            if (_w.Physics.Stuck.IsStuck(b, out string inside))
            {
                tally.SeenInside++;
                if (++streak >= 2) why = $"inside {inside} for {streak} ticks";
            }
            else streak = 0;
            if (b.WorldPosition.Y < ChunkStore.WorldCells.Min.Y) why = "fell out of the world";
            streaks[b] = streak;
            if (why == null) continue;
            tally.Failures++;
            tally.First ??= $"{when}: {b} {why} at {b.WorldPosition}";
        }
    }

    void Teleport(Body b, N.Vector3 to, N.Vector3 velocity = default, bool notify = true)
    {
        if (b.Kind == BodyKind.Player) _w.Player.PlaceOutside(to, velocity);
        else
        {
            b.InParentPosition = to + N.Vector3.UnitY * b.Shape.FeetBelowOrigin;
            b.InParentVelocity = velocity;
            b.InParentAngularVelocity = N.Vector3.Zero;
            b.Asleep = false;
            _w.Host.BindingOf(b)?.Teleport();
        }
        if (notify) _w.Physics.NotifyChanged(Region.Around(to, 2f));
    }

    /// <summary>Puts a body in an open cell against the ship's hull, then builds a block into that cell.</summary>
    bool PlaceBlockOn(Ship ship, Body body, Random rng)
    {
        Structure s = ship.Structure;
        for (int tries = 0; tries < 40; tries++)
        {
            // An open cell just outside a side wall (x ±4), anywhere along the cabin.
            int side = rng.Next(2) == 0 ? -1 : 1;
            var cell = new SInt3(side * 5, rng.Next(1, 5), rng.Next(-9, 7));
            if (s.Has(cell) || !s.Has(new SInt3(side * 4, cell.Y, cell.Z))) continue;
            Block block = Building.Make(s, s.Catalogue.Type("steel"));
            if (Building.Check(s, cell, block) != PlaceError.None) continue;
            N.Vector3 centre = ship.Body.InParentPoint(StructureBridge.CellCenter(s, cell));
            Teleport(body, centre - N.Vector3.UnitY * 0.5f + N.Vector3.UnitY * (body.Kind == BodyKind.Crate ? 0.1f : 0f), notify: false);
            Building.Place(s, cell, block, Claim.None);
            ship.ApplyEdits();
            return true;
        }
        return false;
    }

    // ==== Performance ==========================================================================

    IEnumerable<int> Performance()
    {
        _w.Weather.Calm = false;
        _w.Weather.Sim.Snap(WeatherKind.DustStorm);
        var fleet = new List<Ship>(_w.Ships.Where(s => !s.IsWreck && s.Flight != null));
        for (int i = fleet.Count; i < 20; i++)
        {
            bool rover = i % 3 == 0;
            float x = -70f + (i % 6) * 26f, z = -60f + (i / 6) * 28f;
            fleet.Add(rover
                ? _w.SpawnVessel(SandboxWorld.HoverRover, _w.Ground(x, z) + N.Vector3.UnitY * 2.3f, i * 0.7f, landed: false)
                : _w.SpawnVessel(SandboxWorld.Shuttle, new N.Vector3(x, 60f + i * 3f, z), i * 0.7f, landed: false));
        }
        for (int i = _w.Crates.Count; i < 50; i++)
        {
            float x = -60f + (i % 10) * 12f, z = -50f + (i / 10) * 22f;
            Crate.Spawn(_w, new N.Vector3(x, _w.GroundTop(x, z) + 0.5f + (i % 4) * 3f, z), i);
        }
        int vessels = _w.Ships.Count(s => !s.IsWreck && s.Flight != null), crates = _w.Crates.Count;
        for (int i = 0; i < 40; i++)
        {
            Drive(fleet, i);
            yield return 0;
        }

        // With --fixed-fps (test-all passes it) frames run back to back, so a frame's wall time is
        // one whole physics tick: the shared module, the Jolt step, every script, plus a headless
        // frame that draws nothing. Without it frames wait for real time, and only the module's own
        // step can be timed.
        //
        // Three separate windows, judged on the best one: a busy machine (another test run, a
        // build) slows some windows down, but a real slowdown slows every one of them. The budget
        // is unchanged. Each window also reports the main thread's own CPU time per tick, which a
        // busy machine doesn't inflate (the Jolt step's worker threads aren't in it).
        const int windows = 3, ticks = 100, gap = 10;
        var results = new List<PerfWindow>();
        for (int window = 0; window < windows; window++)
        {
            for (int i = 0; i < gap; i++)
            {
                Drive(fleet, i);
                yield return 0;
            }
            var frameTimes = new List<double>();
            double steps = 0, stepWorst = 0;
            double cpuFrom = ThreadCpuMs();
            long last = Stopwatch.GetTimestamp();
            for (int i = 0; i < ticks; i++)
            {
                Drive(fleet, i);
                yield return 0;
                long now = Stopwatch.GetTimestamp();
                frameTimes.Add(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
                last = now;
                steps += _w.Host.LastStepMs;
                stepWorst = Math.Max(stepWorst, _w.Host.LastStepMs);
            }
            double cpu = (ThreadCpuMs() - cpuFrom) / ticks;
            frameTimes.Sort();
            results.Add(new PerfWindow(frameTimes.Average(), frameTimes[ticks / 2], frameTimes[^1], steps / ticks, stepWorst, cpu));
        }
        int moving = fleet.Count(s => s.Body.InParentVelocity.Length() > 1f);
        bool fixedFps = results.Min(r => r.Median) < 12.0; // real-time frames are paced at 16.7 ms; back-to-back ones are far quicker
        PerfWindow best = fixedFps ? results.MinBy(r => r.Tick) : results.MinBy(r => r.Step);
        string all = string.Join(", ", results.Select(r => $"{r.Tick:F2}"));
        string cpus = string.Join(", ", results.Select(r => double.IsNaN(r.Cpu) ? "n/a" : $"{r.Cpu:F2}"));
        string what = $"performance: {vessels} vessels ({moving} moving) + {crates} crates in a dust storm";
        if (fixedFps)
            Check(vessels >= 20 && crates >= 50 && moving >= 18 && best.Tick < 2.0,
                $"{what}: a whole physics tick (shared module, Jolt step, scripts and an empty headless frame) takes {best.Tick:F2} ms on average " +
                $"in the best of three {ticks}-tick windows (budget 2 ms; windows {all} ms; best window's median {best.Median:F2}, worst {best.Worst:F2}); " +
                $"the shared module's own step {best.Step:F3} ms, worst {best.StepWorst:F3}; main-thread CPU per tick {cpus} ms (Windows counts thread time in 15.6 ms steps: ±{15.6 / ticks:F2})");
        else
            Check(vessels >= 20 && crates >= 50 && moving >= 18 && best.Step < 2.0,
                $"{what}: the shared module's step takes {best.Step:F3} ms on average in the best of three windows " +
                $"({string.Join(", ", results.Select(r => $"{r.Step:F3}"))} ms), worst {best.StepWorst:F3} ms " +
                "(run with --fixed-fps 60, as test-all does, to time the whole tick including the Jolt step)");
    }

    /// <summary>One timing window: wall-clock tick (average, median, worst), the module's step (average, worst) and main-thread CPU per tick, all ms.</summary>
    readonly record struct PerfWindow(double Tick, double Median, double Worst, double Step, double StepWorst, double Cpu);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    /// <summary>The CPU time this thread has used so far, ms (Windows only; NaN elsewhere).</summary>
    static double ThreadCpuMs()
    {
        if (!OperatingSystem.IsWindows()) return double.NaN;
        uint id = GetCurrentThreadId();
        foreach (ProcessThread t in Process.GetCurrentProcess().Threads)
            if (t.Id == id) return t.TotalProcessorTime.TotalMilliseconds;
        return double.NaN;
    }

    static void Drive(List<Ship> fleet, int t)
    {
        for (int i = 0; i < fleet.Count; i++)
        {
            Ship s = fleet[i];
            if (s.Flight == null || s.IsWreck) continue;
            s.Flight.Input = PilotInput.Hands(new Vector3(0f, 0f, -0.3f), new Vector3(0f, i % 2 == 0 ? 0.6f : -0.6f, 0f)); // tight circles, so nobody leaves the map
        }
    }

    /// <summary>
    /// The cells of everything that can fly a craft (<see cref="StructureStats.PoweredForFlight"/>): its generators, solar panels and
    /// capacitors, found on its build; never its core, whose own charge runs lights only.
    /// </summary>
    static SInt3[] FlightPower(Ship s) =>
        s.Structure.Blocks().Where(e => s.Structure.TypeOf(e.Item2) is var t && (t.Power > 0 || t.Charge > 0 && !t.IsCore)).Select(e => e.Item1).ToArray();

    // ==== Reporting ============================================================================


}
