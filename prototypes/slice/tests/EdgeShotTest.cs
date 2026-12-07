using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Shots across the map's edge (T2.3 slice 1a): a round keeps its path and hits on the far side when the focus goes round the map
/// while it flies, whoever fired it and however the focus went round. The sleeper stands on dry land 3 m short of the east edge,
/// a creature of the world's walkers 22 m past it (held still); a round is fired at it, and on the next tick the focus goes round
/// the map: the sleeper put 10 m past the edge on foot, or the ship they sit in set down there. Three ways: a line rifle in their
/// hands, an NPC's round (a creature's, from beside them) and a round from the ship they sit in. A world with no dry stretch
/// across its east edge is rolled again (another of its kind), three times at most.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/EdgeShotTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class EdgeShotTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    Game.Game _game;
    Driver _drive;
    SurfaceZone Z => _game.Zone;
    WildlifePatch W => Z.Wildlife;
    float Width => Z.Planet.Terrain.Width;

    /// <summary>Run windowed with <c>--shots=DIR</c>: each way's aim and its hit saved there as pictures.</summary>
    readonly string _shots = Arg("shots");
    int _way;
    /// <summary>The last way's outcome (<see cref="Across"/>): the creature hurt with the focus gone round, and the numbers.</summary>
    bool _hit;
    string _seen;
    void Snap(string name) { if (_shots != null) GetViewport().GetTexture().GetImage().SavePng($"{_shots}/edge-{_way}-{name}.png"); }

    protected override IEnumerable<int> Scenario()
    {
        var wanted = new Wanted("dry stretch with a clear line across the map's east edge", tries: 3);
        foreach (WorldChoice world in World.Rerolls())
        {
            if (!wanted.Again) yield break;
            _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
            AddChild(_game);
            _drive = new Driver(_game);
            foreach (int x in _drive.UntilPlaying()) yield return x;
            Quiet(_game);
            float? found = null;
            foreach (float z in Stretches().Take(4))
            {
                foreach (int x in StandAt(_game, Ground(Width - 3f, z))) yield return x;
                foreach (int x in WildlifeHere(_game)) yield return x;
                Vector3 aim = Ground(Width + 22f, z) + Vector3.Up * 1.2f;
                if (new[] { _game.Survivor.WorldEye(), NpcMuzzle(z), ShipMuzzle(z) }.All(m => !Z.Look(m, (aim - m).Normalized(), m.DistanceTo(aim), Mask.ShotStop, out _))) { found = z; break; }
                GD.Print($"  (a line across the edge at z {z:F0} is blocked: the next stretch)");
            }
            if (found is float at)
            {
                wanted.Have();
                foreach (int x in Cases(at)) yield return x;
            }
            else wanted.Lacked(world.ToString());
            _game.QueueFree();
            yield return 0;
        }
    }

    Vector3 Ground(float x, float z) => Z.Grounds.NaturalAt(x, z);

    /// <summary>Where the NPC's rounds leave (beside the sleeper, at eye height) and the ship's (over its roof, set down 10 m short of the edge).</summary>
    Vector3 NpcMuzzle(float z) => Ground(Width - 3f, z - 4f) + Vector3.Up * 1.6f;
    Vector3 ShipMuzzle(float z) => Ground(Width - 10f, z - 12f) + Vector3.Up * 4f;

    /// <summary>Rows across the east edge (in order up the map) where every spot the cases use is dry land, all within 3 m of one height.</summary>
    IEnumerable<float> Stretches()
    {
        float h = Z.Planet.Terrain.Height;
        for (int k = 0; k < 64; k++)
        {
            float z = h * (k + 0.5f) / 64f;
            var spots = new[] { (Width - 10f, z - 12f), (Width + 12f, z - 12f), (Width - 3f, z - 4f), (Width - 3f, z), (Width + 10f, z + 6f), (Width + 11f, z), (Width + 22f, z) };
            float lo = float.MaxValue, hi = float.MinValue;
            bool dry = true;
            foreach (var (x, sz) in spots)
            {
                float y = Ground(x, sz).Y;
                dry &= !Z.Planet.Source.WaterSurfaceAt(Planets.Gen.Mathx.WrapX(x, Z.Planet.Width), Planets.Gen.Mathx.Wrap(sz, Z.Planet.Height), out float sea) || sea < y - 0.5f;
                (lo, hi) = (MathF.Min(lo, y), MathF.Max(hi, y));
            }
            if (dry && hi - lo < 3f) yield return z;
        }
    }

    IEnumerable<int> Cases(float z)
    {
        PlanetFauna fauna = CreatureShotTest.FaunaOf(_game);
        for (ulong k = 1; k <= 8 && !Walkers(fauna).Any(); k++) fauna = new FaunaGenerator(Z.Data.Wildlife.Fauna).Generate(Z.Planet.Spec.Seed ^ (k * 0x9E3779B97F4A7C15UL), 0.25f, bloom: false);
        List<Species> walkers = Walkers(fauna).OrderBy(s => s.Body.Size).ToList();
        if (walkers.Count == 0) { Fail("no walker in this world's fauna or 8 others rolled to set down past the edge"); yield break; }
        Species target = walkers[walkers.Count / 2], small = walkers[0];
        GD.Print($"  (set-up: the sleeper 3 m short of the east edge at z {z:F0}; a {target.CommonName} set down 22 m past it, held still, for each way)");
        WeaponDef rifle = WeaponTest.Arm(_game, "line-rifle");

        foreach (int x in Across(z, target,
            aim => { _game.Arms.Fire(_game.Local, rifle, 3); },
            () => _game.Survivor.PlaceOutside(Ground(Width + 10f, z + 6f).ToNumerics()))) yield return x;
        Check(_hit, $"a round the sleeper fires across the map's edge on foot hits the creature on the far side as they cross ({_seen})");

        Creature shooter = null;
        foreach (int x in Across(z, target,
            aim =>
            {
                shooter = W.Sim.Spawn(small, W.PatchLocal(Ground(Width - 3f, z - 4f)));
                Vector3 muzzle = NpcMuzzle(z);
                for (int i = 0; i < 3; i++) _game.Arms.FireFrom(rifle, muzzle, aim - muzzle, 0f, shooter);
            },
            () => _game.Survivor.PlaceOutside(Ground(Width + 10f, z + 6f).ToNumerics()))) yield return x;
        Check(_hit, $"an NPC's round fired across the map's edge hits the creature on the far side as the sleeper crosses ({_seen})");
        if (shooter != null) W.Sim.Remove(shooter);

        // Back on the near side on foot first, the wildlife caught up: the seat is then a step away, not across the map.
        foreach (int x in StandAt(_game, Ground(Width - 3f, z))) yield return x;
        foreach (int x in WildlifeHere(_game)) yield return x;
        Vessel ship = null;
        foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
        Land(ship, Ground(Width - 10f, z - 12f));
        foreach (int x in _drive.Wait(20)) yield return x;
        bool seated = _game.Survivor.Sit(ship);
        foreach (int x in _drive.Wait(10)) yield return x;
        GD.Print($"  (set-up: the {ship.Name} set down 10 m short of the edge, the sleeper in its seat: {seated})");
        foreach (int x in Across(z, target,
            aim =>
            {
                Vector3 from = ShipMuzzle(z);
                _game.Arms.FireMounted(rifle, from, (aim - from).Normalized(), Vector3.Zero, ship, _game.Local);
                _game.Arms.FireMounted(rifle, from, (aim - from).Normalized(), Vector3.Zero, ship, _game.Local);
                _game.Arms.FireMounted(rifle, from, (aim - from).Normalized(), Vector3.Zero, ship, _game.Local);
            },
            () => Land(ship, Ground(Width + 12f, z - 12f)))) yield return x;
        Check(_hit, $"a round from the ship the sleeper sits in, fired across the map's edge, hits the creature on the far side as the ship crosses ({_seen})");
        _game.Survivor.StandUp();
    }

    static IEnumerable<Species> Walkers(PlanetFauna f) => f.Species.Where(s => !s.Flies && s.Rig == RigKind.Legged);

    /// <summary>A vessel set down on its gear at a point, its heading kept (a setup shortcut).</summary>
    static void Land(Vessel v, Vector3 at)
    {
        v.Controller.PlaceLanded(v.Body, at.ToNumerics() + System.Numerics.Vector3.UnitY * v.Body.Shape.FeetBelowOrigin, MathX.Heading(v.Body.Rotation));
        v.Binding.Teleport();
    }

    /// <summary>
    /// One way: the sleeper on the near side, a creature set down 22 m past the edge and posed, rounds fired at its middle, and on the
    /// next tick the focus sent round the map (<paramref name="cross"/>); then, within two seconds, the creature hurt, with the focus
    /// gone round (the wildlife's frame moved by a whole map): <see cref="_hit"/>, and what was seen in <see cref="_seen"/>, for the
    /// way's own check. The creature is taken away after.
    /// </summary>
    IEnumerable<int> Across(float z, Species s, Action<Vector3> fire, Action cross)
    {
        if (_game.Survivor.Seated == null) foreach (int x in StandAt(_game, Ground(Width - 3f, z))) yield return x;
        foreach (int x in WildlifeHere(_game)) yield return x;
        Creature c = W.Sim.Spawn(s, W.PatchLocal(Ground(Width + 22f, z)));
        for (int i = 0; i < 180 && !(c.Rig is { HitCount: > 0 } r && r.BoundsCenter.DistanceTo(c.Position) < r.BoundsRadius + 1f); i++) yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x; // (faded in: it shows in the pictures)
        Vector3 aim = c.Rig != null ? W.FromPatch(c.Rig.BoundsCenter) : W.FromPatch(c.Position) + Vector3.Up;
        if (_game.Survivor.Seated == null) foreach (int x in _drive.LookAt(aim, 3)) yield return x;
        _way++;
        Snap("aimed");
        float was = c.Health;
        Vector3 origin = W.Origin;
        fire(aim);
        yield return 0;
        cross();
        for (int i = 0; i < 120 && c.Health >= was && !c.Dead; i++) yield return 0;
        Snap("hit");
        float went = W.Origin.X - origin.X;
        _hit = c.Health < was && MathF.Abs(MathF.Abs(went) - Width) < 1f;
        _seen = $"{was:F0} to {c.Health:F0} health; the focus went round the map by {went:F0} m, the map {Width:F0} m across; struck last: {_game.Arms.Recent()}";
        W.Sim.Remove(c);
    }
}
