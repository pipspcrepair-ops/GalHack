using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A big ship's lights (<see cref="StructureMesh"/>): from each end and the middle of a hall like the wide frigate's bay every lamp of it
/// burns in full, though a hundred others are nearer; its floor, ten metres under them at their brightest, is lit from end to end; every
/// spotlight is lit when stood by, and all that light the ground ahead are lit together from the pilot's chair, however many others
/// there are; on a craft with more than can be lit no lamp jumps as the viewer walks, and those in sight are lit before any behind walls;
/// setting one lamp leaves the others' lights be;
/// and a spotlight's beam is seen only in air, the bay's own or the world's, though it lights as much without.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/LampsTest.tscn
/// </summary>
public partial class LampsTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    Vessel _craft;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Random _rng = Rolls.Of(nameof(LampsTest));

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(10);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_craft != null) _craft.Power.ChargeMJ = _craft.Power.CapacityMJ; // STAGING: a full bank
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>The lamps or spotlights of the craft that burn, by the cell each is nearest, and how bright.</summary>
    Dictionary<Int3, Light3D> Burning(bool spots)
    {
        Structure s = _craft.Structure;
        var cells = s.Devices().Where(d => spots ? s.TypeOf(d.block).IsSpotlight : s.TypeOf(d.block).IsLight).Select(d => d.pos).ToList();
        var lit = new Dictionary<Int3, Light3D>();
        foreach (Light3D l in _craft.View.FindChildren("*", spots ? "SpotLight3D" : "OmniLight3D", true, false).Cast<Light3D>())
            if (!l.IsQueuedForDeletion() && l.IsVisibleInTree() && l.LightEnergy > 0f)
                lit[cells.MinBy(c => l.Position.DistanceSquaredTo(new Vector3(c.X, c.Y, c.Z)))] = l;
        return lit;
    }

    IEnumerable<int> Look(Vector3 from, Vector3 to, int ticks = 3)
    {
        Vector3 at = _craft.ToWorld(from.ToNumerics()), look = _craft.ToWorld(to.ToNumerics());
        _game.FixedCamera = new Transform3D(Basis.LookingAt((look - at).Normalized(), Vector3.Up), at);
        foreach (int x in _drive.Wait(ticks)) yield return x;
    }

    IEnumerable<int> Stand(Structure s)
    {
        Vector3 start = _game.Start + Vector3.Right * (_craft == null ? 0f : 120f); // (clear of the one before it)
        _craft = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), new Vector3(start.X, _game.Zone.Grounds.NaturalAt(start.X, start.Z).Y + 60f, start.Z).ToNumerics(), 0f); // (over the ground, out of everything's way)
        foreach (int x in _drive.Wait(60)) yield return x;
        for (int i = 0; i < 600 && _craft.View.Sight == null; i++) yield return 0; // (its lamps are lit once a worker has gone over it)
        if (!_craft.Powered) Fail($"set-up: the craft has no power ({_craft.Structure.Count} blocks)");
    }

    /// <summary>What a light throws on a spot of floor, as the renderer has it (its falloff to nothing at its reach, by the slant).</summary>
    static float On(OmniLight3D l, Vector3 floor)
    {
        Vector3 to = l.Position - floor;
        float d = to.Length(), near = MathF.Max(0f, 1f - MathF.Pow(d / l.OmniRange, 4f));
        return l.LightEnergy * near * near * MathF.Pow(d, -l.OmniAttenuation) * MathF.Max(0f, to.Y / d);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        Catalogue cat = _game.Zone.Data.Catalogue;

        // The frigate's own count: 113 lamps and 20 spotlights.
        var (hull, ahead, others) = LampCraft.Make(cat, _rng);
        foreach (int x in Stand(hull)) yield return x;
        float full = 0f;
        foreach (var (where, eye, to) in new[] { ("one end", new Vector3(-19.5f, 2.2f, -0.5f), new Vector3(19f, 4f, -0.5f)), ("the middle", new Vector3(-0.5f, 2.2f, -0.5f), new Vector3(19f, 4f, -0.5f)), ("the other end", new Vector3(18.5f, 2.2f, -0.5f), new Vector3(-20f, 4f, -0.5f)) })
        {
            foreach (int x in Look(eye, to)) yield return x;
            var lit = Burning(false);
            full = MathF.Max(full, lit.Count == 0 ? 0f : lit.Values.Max(l => l.LightEnergy));
            int burn = LampCraft.Hall.Count(c => lit.TryGetValue(c, out Light3D l) && l.LightEnergy > 0.99f * full);
            Check(burn == LampCraft.Hall.Length, $"from {where} of a 40 m hall all {LampCraft.Hall.Length} of its lamps burn in full ({burn}, of {lit.Count} lit on the craft)");
        }
        var hall = Burning(false).Where(l => LampCraft.Hall.Contains(l.Key)).Select(l => (OmniLight3D)l.Value).ToList();
        var floor = (from x in Enumerable.Range(LampCraft.X0 + 1, 38) from z in Enumerable.Range(LampCraft.Z0 + 1, 16) select hall.Sum(l => On(l, new Vector3(x, 0.5f, z)))).ToList();
        // Under a lamp of today's brightness a room's floor, 3 m under it, has 0.34: a fifth of that is plainly lit.
        Check(floor.Min() > 0.03f && floor.Max() < floor.Min() * 5f, $"the floor ten metres under them is lit from end to end, the darkest spot {floor.Min():F3}, the brightest {floor.Max():F3}");

        var stood = new List<string>();
        foreach (Int3 c in ahead.Concat(others))
        {
            var beam = _craft.Structure.TryGet(c, out Block b) ? _craft.Structure.LookOf(b).Beam : null;
            System.Numerics.Vector3 q = _craft.Structure.PointOf(c, b, beam.Lens + beam.Aim * 2f);
            foreach (int x in Look(new Vector3(q.X, q.Y, q.Z), new Vector3(c.X, c.Y, c.Z), 2)) yield return x;
            if (!Burning(true).TryGetValue(c, out Light3D l) || l.LightEnergy < 8.99f) stood.Add($"{c}");
        }
        Check(stood.Count == 0, $"each of {ahead.Count + others.Count} spotlights is lit when stood by{(stood.Count == 0 ? "" : $"; not {string.Join(", ", stood)}")}");

        // Twice as many as can be lit, most of them behind the pilot.
        const int Fore = 20, Rest = 2 * StructureMesh.MaxSpots - Fore;
        (hull, ahead, others) = LampCraft.Make(cat, _rng, over: 2 * StructureMesh.MaxLights, ahead: Fore, others: Rest);
        foreach (int x in Stand(hull)) yield return x;
        foreach (int x in Look(LampCraft.Chair, LampCraft.Chair + new Vector3(0f, -0.2f, -1f))) yield return x;
        var beams = Burning(true);
        int forward = ahead.Count(c => beams.TryGetValue(c, out Light3D l) && l.LightEnergy > 8.99f);
        Check(forward == ahead.Count && beams.Count <= StructureMesh.MaxSpots,
            $"from the pilot's chair all {ahead.Count} spotlights on the ground ahead are lit together, {others.Count} others about ({forward} of them, {beams.Count} lit in all)");

        // Along the upper deck and back round outside: 256 lamps over it, of which 128 can be lit, at a run.
        var share = new Dictionary<(bool, Int3), float>();
        float jump = 0f, most = 0f;
        int changed = 0, frames = 0;
        string at = "";
        var way = new[] { new Vector3(-19f, 13f, -8f), new Vector3(18f, 13f, 7f), new Vector3(18f, 13f, 30f), new Vector3(-40f, 5f, 20f), new Vector3(-40f, 5f, -30f), new Vector3(10f, 5f, -40f) };
        for (int leg = 1; leg < way.Length; leg++)
        {
            frames = 0; // (turned to face the next one: a run in a straight line is what's measured)
            float length = way[leg].DistanceTo(way[leg - 1]);
            for (float d = 0f; d < length; d += Step)
            {
                Vector3 here = way[leg - 1].Lerp(way[leg], d / length);
                foreach (int x in Look(here, here + (way[leg] - way[leg - 1]) / length, 1)) yield return x;
                var now = new Dictionary<(bool, Int3), float>();
                foreach (bool spots in new[] { false, true })
                    foreach (var (c, l) in Burning(spots))
                        now[(spots, c)] = l.LightEnergy / (l is SpotLight3D ? 9f : LampCraft.Hall.Contains(c) ? 1.4f * 3.4f : 1.4f);
                if (frames++ > 0)
                    foreach (var key in share.Keys.Union(now.Keys))
                    {
                        float by = MathF.Abs(now.GetValueOrDefault(key) - share.GetValueOrDefault(key));
                        if (share.ContainsKey(key) != now.ContainsKey(key)) changed++;
                        if (by > jump) (jump, at) = (by, $"{key} on leg {leg}");
                    }
                most = MathF.Max(most, now.Count);
                share = now;
            }
        }
        // Both the lamp and the edge it fades at can move a step's length each: a step of 0.1 m is a twentieth of its light at most.
        Check(changed > 0 && jump <= 2f * Step / StructureMesh.Band + 0.01f,
            $"none of {2 * StructureMesh.MaxLights + LampCraft.Hall.Length} lamps and {Fore + Rest} spotlights jumps as the viewer runs past: {changed} came on or went out, the quickest by {jump:P0} of its light a step ({at}; {most} lit at most)");

        // One lamp set otherwise: its light is new, every other stands.
        var before = Burning(false).ToDictionary(l => l.Key, l => l.Value.GetInstanceId());
        Int3 one = before.Keys.ElementAt(_rng.Next(before.Count));
        _craft.StyleLights(one, l => l.WithColor(0xff3322));
        foreach (int x in _drive.Wait(20)) yield return x;
        var after = Burning(false).ToDictionary(l => l.Key, l => l.Value.GetInstanceId());
        int kept = before.Count(l => after.TryGetValue(l.Key, out ulong id) && id == l.Value);
        Check(kept == before.Count - 1 && after.ContainsKey(one), $"one lamp's colour set leaves the other {before.Count - 1} lights as they stand ({kept})");

        foreach (int x in Corridor(cat)) yield return x;

        // A spotlight in a sealed bay and one out on the hull, in space: the bay's beam is seen while it has air.
        BlockType spot = cat.Type("spotlight");
        var bay = new Structure(cat) { Name = "Bay", Mode = CoreMode.Base };
        Block plate = Building.Make(bay, cat.Type("iron-plated"));
        for (int x = -4; x <= 4; x++) for (int y = 0; y <= 5; y++) for (int z = -5; z <= 5; z++)
            if (Math.Abs(x) == 4 || y is 0 or 5 || Math.Abs(z) == 5) bay.Set(new Int3(x, y, z), plate);
        Int3 inside = new(0, 2, 4), outside = new(0, 2, 6), hole = new(_rng.Next(-3, 4), _rng.Next(1, 5), -5);
        bay.Set(inside, Building.Make(bay, spot, rot: LampCraft.Rot(Dir.PosY, Dir.PosZ)));
        bay.Set(outside, Building.Make(bay, spot, rot: LampCraft.Rot(Dir.PosY, Dir.NegZ)));
        bay.Set(new Int3(-3, 1, 3), Building.Make(bay, cat.Types.First(t => t != null && t.IsLifeSupport)));
        bay.SetCore(new Int3(3, 1, 4), // (it seals like a wall: clear of the one that's opened)
            Building.Make(bay, cat.CoreType), Claim.Sleepers);
        bay.DirtyChunks.Clear();
        foreach (int x in Stand(bay)) yield return x;
        foreach (int x in Look(new Vector3(0f, 2.5f, -3f), new Vector3(0f, 2f, 4f), 90)) yield return x;
        SurfaceZone zone = _game.Zone;
        float open = zone.AirShareAt(_craft.ToWorld(new System.Numerics.Vector3(0f, 2f, 6f)));
        var (airIn, airOut) = (Beam(inside), Beam(outside));
        Check(MathF.Abs(airOut - open) < 0.02f && airIn >= airOut - 0.02f, $"a spotlight's beam is as bright as the world's air is thick ({airOut:F2} out on the hull, {open:F2} the air there; {airIn:F2} in the bay)");
        zone.SpaceStandIn = _game.Spaceflight.Space;
        foreach (int x in _drive.Wait(90)) yield return x;
        var (shutIn, shutOut) = (Beam(inside), Beam(outside));
        bool held = _craft.Rooms.At(inside) is { Sealed: true };
        // (Shut in as thin as the world's own, its air is still being filled by the life support: the beam is as bright as there is of it.)
        float airOf = _craft.AirOf(_craft.Rooms.At(inside)) is { } bayAir ? (float)(bayAir.Oxygen / zone.Data.Rules.Climate.SealedRoomOxygen) : 0f;
        _craft.Structure.Clear(hole);
        _craft.ApplyEdits();
        foreach (int x in _drive.Wait(90)) yield return x;
        if (_craft.Rooms.At(inside) is { Sealed: true }) Fail($"set-up: the bay is still sealed with its wall's block at {hole} gone");
        var (openIn, lights) = (Beam(inside), Burning(true));
        zone.SpaceStandIn = null;
        Check(held && shutIn > 0.1f && MathF.Abs(shutIn - airOf) < 0.06f && shutOut == 0f && openIn == 0f, $"in space a sealed bay's spotlight keeps its beam, as bright as its air ({shutIn:F2} of {airOf:F2}), one out on the hull has none ({shutOut:F2}), and the bay's goes with its air when a wall block does ({openIn:F2})");
        Check(lights.Count == 2 && lights.Values.All(l => l.LightEnergy > 8.99f), $"and with no beam to be seen both still light what they shine on ({lights.Count} lit)");
        _game.FixedCamera = null;
    }

    /// <summary>How bright a spotlight's beam is drawn, 0 not at all to 1.</summary>
    float Beam(Int3 lamp) => Burning(true).TryGetValue(lamp, out Light3D l) && l.GetNode<GeometryInstance3D>("Shaft") is { Visible: true } shaft ? shaft.GetInstanceShaderParameter("share").AsSingle() : 0f;

    /// <summary>How far the viewer goes a frame, m: a run.</summary>
    const float Step = 0.1f;
}
