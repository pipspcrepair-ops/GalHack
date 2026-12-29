using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A craft that stands turned to its slope (T4.5; the owner, 27 Dec: "allow the ship to tilt so it can rest on the slope."). --part=against: the turn PLACE has for a spot, against every turn within the
/// limit. --part=slope: every stock craft on legs set down by PLACE where its legs take up no ground ahead with it level, and the Frigate and the Shuttle turned as far as any may be: every foot on the
/// ground, and it stands so whatever wakes it, with somebody and a crate about its deck, saved and loaded, with its ground gone and back; then it lifts off.
/// --part=afar: shot at, a craft shot down beside it and the ground blown out from under it, with nobody within 100 m, where nothing is solid under it.
/// A run of the whole scene takes two of the five craft on slopes and two of the four cases from afar, by its own roll, so it stays inside a gate's 900 s (all of them take 1,000 and more); a part
/// asked for by its name takes them all.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/CraftTiltTest.tscn [-Extra '--seed=N','--type=K','--part=slope','--craft=Shuttle','--shots=folder'] [-Window]
/// </summary>
public partial class CraftTiltTest : FocusScene
{
    protected override double WatchdogMinutes => 40;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the craft and the ground, never the sleeper's body");
        _game.Mode = GameMode.Creative;
        foreach (int x in Harness.Noon(Zone)) yield return x;
        if (Arg("part") is null or "against") foreach (int x in Against()) yield return x;
        if (Arg("part") is null or "slope") foreach (int x in OnSlopes()) yield return x;
        if (Arg("part") is null or "afar") foreach (int x in FromAfar()) yield return x;
        if (Arg("part") is "steepest") foreach (int x in AtTheLimit(new(), new(), new(), _ => { })) yield return x;
    }

    /// <summary>Where no turn has every foot down, the rule's may leave this much more under one than the least of all, m. (Of 3,200 such spots of eight kinds of world, 0.21 at the most.)</summary>
    const float Hangs = 0.3f;

    /// <summary>The turn PLACE's rule has for a spot (<see cref="Standing.Turned"/>) against every turn within the limit, a degree and ten degrees of the compass at a time, on the ground as it is.</summary>
    IEnumerable<int> Against()
    {
        Underfoot ground = Underfoot.Ground(Zone);
        var worse = new List<string>();
        int spots = 0, whole = 0, hang = 0, none = 0;
        double ms = 0;
        foreach (string name in Crafts)
        {
            Structure plan = Starter(name);
            Standing stands = StandsOf(plan);
            var random = Rolls.Of($"against {name}");
            for (int i = 0, n = 0; i < 4000 && n < 12; i++)
            {
                if (i % 5 == 0) yield return 0;
                float a = random.NextSingle() * MathF.Tau, d = 60f + random.NextSingle() * (i < 1000 ? 4000f : 7000f);
                Vector3 at = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
                if (Zone.Water != null && Zone.Water.LiquidAt(at.X, at.Z, out _)) continue;
                var level = new Basis(Vector3.Up, random.Next(4) * MathF.PI * 0.5f);
                if (stands.On(ground, level, at.X, at.Z, 9f) is not { Gap: > 0.3f }) continue; // (ground its legs don't take up with it level, and no cliff)
                n++;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Standing.Stance? rule = stands.Turned(ground, level, at.X, at.Z, stands.MostTurn);
                ms += clock.Elapsed.TotalMilliseconds;
                (float Gap, int Lean) least = (stands.Past, 0);
                for (int lean = 0; lean <= (int)MostTurn; lean++)
                    for (int way = 0; way < (lean == 0 ? 1 : 36); way++)
                    {
                        float b = Mathf.DegToRad(way * 10), s = MathF.Sin(Mathf.DegToRad(lean));
                        Basis turned = new Basis(new Quaternion(Vector3.Up, new Vector3(MathF.Cos(b) * s, MathF.Sqrt(1f - s * s), MathF.Sin(b) * s))) * level;
                        if (stands.On(ground, turned, at.X, at.Z, least.Gap) is var (_, gap) && gap < least.Gap - 0.02f) least = (gap, lean);
                    }
                yield return 0;
                spots++;
                bool some = least.Gap < stands.Past;
                string every = some ? $"{least.Gap:F2} m left under a foot at {least.Lean} degrees" : "none";
                if (rule is not { } r)
                {
                    if (least.Gap < stands.Past - Hangs) worse.Add($"{name} at {at:F0}: none, and of every turn {every}");
                    else none++;
                    continue;
                }
                if (r.Gap < 0.02f) whole++;
                else hang++;
                float lean_ = Mathf.RadToDeg(r.Lean);
                if (r.Gap > least.Gap + (least.Gap < 0.02f ? 0.02f : Hangs) || least.Gap < 0.02f && lean_ > least.Lean + 1.5f || lean_ > MostTurn + 0.1f) worse.Add($"{name} at {at:F0}: {r.Gap:F2} m left at {lean_:F1} degrees, and of every turn {every}");
            }
        }
        Check(spots > 0 && worse.Count == 0, $"the turn PLACE has for a slope is the least that has every foot down, or leaves the least under one: none of every turn within the limit does better (of {spots} spots {whole} with every foot down, {hang} with one over the ground, {none} with none; {ms / Math.Max(1, spots):F1} ms each{All(worse)})");
    }

    Structure Starter(string name) => TestRows.Ours(_game.Menu.Root.Blueprints.Library.Starters.FirstOrDefault(e => e.Name == name)?.Plan ?? throw new InvalidOperationException($"SET-UP MISS: no stock {name}"));

    // ---- Getting aboard --------------------------------------------------------------------------------------

    /// <summary>STAGING: a craft standing turned at a spot, as its record would put it back.</summary>
    Vessel Stand(Structure plan, Basis lean, Vector3 at)
    {
        _game.Builder.FellUnder(plan, new Transform3D(lean, at));
        Vessel v = Vessel.Spawn(Zone, TestRows.Ours(plan), at.ToNumerics(), 0f, landed: true);
        v.Body.InParentRotation = lean.GetRotationQuaternion().ToNumerics();
        v.Binding.Teleport();
        return v;
    }

    static readonly string[] Ways = { "walks in", "in with a hop", "in on the jetpack" };

    /// <param name="sill">How far that point is from the edge of its way in, m.</param>
    /// <summary>In by the way in to a point past its door: walking, hopping where that stops them, then on the jetpack. How they got there, or null.</summary>
    IEnumerable<int> Into(Vessel v, Func<Vector3, Vector3> world, Vector3 inside, float sill, Action<string> came)
    {
        var drive = Play.Drive;
        for (int way = 0; way < Ways.Length; way++)
        {
            float best = float.PositiveInfinity;
            int since = 0;
            Vector3 was = _game.Survivor.WorldFeet;
            for (int t = 0; t < 900 && since < (way == 2 ? 300 : 100); t++)
            {
                Vector3 to = world(inside), feet = _game.Survivor.WorldFeet;
                N3 off = v.Body.InParentToLocal(feet.ToNumerics()) - inside.ToNumerics();
                float left = new Vector2(off.X, off.Z).Length();
                if (_game.Survivor.Aboard == v && left < 0.8f && MathF.Abs(off.Y) < 0.6f)
                {
                    drive.Controls.Hold(Key.W, false);
                    drive.Controls.Hold(Key.S, false);
                    drive.Controls.Hold(Key.Space, false);
                    foreach (int x in drive.Wait(5)) yield return x;
                    came($"{Ways[way]} in {t / 60f:F1} s");
                    yield break;
                }
                (best, since) = left < best - 0.05f ? (left, 0) : (best, since + 1);
                drive.Face(to + MathX.Up(v.Body.WorldRotation).ToGodot() * 1.6f);
                // (On the jetpack, up to its floor out in front of it first, then in: under it, its hull is in the way.)
                bool under = way == 2 && off.Y < -0.15f;
                drive.Controls.Hold(Key.W, !under || left > sill + 1.5f);
                drive.Controls.Hold(Key.S, under && left < sill + 1f);
                bool floor = _game.Survivor.Body.OnFloor;
                // (Up to its floor and no higher: a hop under a door two metres high only knocks their head on it.)
                // (On the jetpack by where they'll be a quarter of a second on: burnt only once under the floor's height, it lets them sink past it onto the edge, which throws them back out, over and over.)
                float soon = off.Y + (_game.Survivor.WorldFeet - was).Y * 15f;
                was = _game.Survivor.WorldFeet;
                drive.Controls.Hold(Key.Space, way == 1 ? off.Y < -0.1f && t % 30 < 4 : way == 2 && (floor ? off.Y < -0.1f && t % 20 < 10 : soon < 0.1f));
                yield return 0;
            }
            GD.Print($"  ({Ways[way]}: stopped {best:F1} m short, at {v.Body.InParentToLocal(_game.Survivor.WorldFeet.ToNumerics())} on it, {(_game.Survivor.Aboard == v ? "aboard" : "not aboard")}, on a floor {_game.Survivor.Body.OnFloor}; doors {string.Join("/", v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).IsDoor).Select(b => Slice.Vessels.BlockDoors.IsOpen(v, b.pos) ? "open" : "shut"))}; touching {string.Join(" / ", Touched())})");
            drive.Controls.Hold(Key.W, false);
            drive.Controls.Hold(Key.S, false);
            drive.Controls.Hold(Key.Space, false);
            foreach (int x in drive.Wait(20)) yield return x;
        }
    }

    /// <summary>What the sleeper's body is against now: each thing, and which way its face looks in their own frame.</summary>
    IEnumerable<string> Touched()
    {
        CharacterBody3D c = _game.Survivor.Node;
        for (int i = 0; i < c.GetSlideCollisionCount(); i++)
            if (c.GetSlideCollision(i) is { } hit) yield return $"{(hit.GetCollider() as Node)?.Name} facing {hit.GetNormal():F2} at {hit.GetPosition():F2}";
    }

    /// <summary>--shots=folder: all of a craft from the side its way in is seen from, level with it.</summary>
    IEnumerable<int> Shot(Vessel v, string name, Vector3 wayIn)
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        System.IO.Directory.CreateDirectory(dir);
        Vector3 middle = v.Body.WorldPosition.ToGodot(), away = ((wayIn - middle) with { Y = 0f }).Normalized();
        Vector3 from = middle + away.Rotated(Vector3.Up, 1.1f) * (RoughGroundSweep.Reach(v.Structure) * 1.5f + 5f);
        foreach (int x in Harness.Noon(Zone, middle)) yield return x;
        from.Y = MathF.Max(Zone.Grounds.Natural(from.X, from.Z) + 1.7f, middle.Y);
        _game.Visor.Visible = false;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(middle - from, Vector3.Up), from);
        for (int i = 0; i < 90; i++) yield return 0;
        Image shot = GetViewport().GetTexture().GetImage();
        shot.Resize(800, 450);
        string file = $"{dir}/{World.Kind}-{name.ToLowerInvariant()}.png";
        GD.Print(shot.SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
