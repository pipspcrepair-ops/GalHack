using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Gyros turn a ship, and its weight is felt (F16; owner, 23 Dec: "Gyros need to be working dude. We can have a feeling of heft by
/// accelerating into turns based on weight"). In flight, the stick held over and let go: every stock craft, and a hull of a frigate's
/// weight and length with one T3 gyro and with two, turns at what its gyros give for its mass up to 90 degrees a second, a heavier one
/// taking longer to gather and as long to come out of it. Its pilot ends half a turn on the heading, and whoever stands on its bow stays there.
/// What a craft carries, in its hold or parked on it, never slows its turn: it gathers into it longer, by the weight the load adds.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/TurnTest.tscn [-Extra '--seed=N','--type=K','--plan=file.gbp'] [-Window]
/// </summary>
public partial class TurnTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    /// <summary>What the owner asked for, in figures of the test's own: the top rate (degrees a second), and the time to gather (s) up to 20 t and from there by the cube root of the craft's own mass, longer again in step with the weight its load adds.</summary>
    const float Top = 90f;
    static float StopOf(float own) => 0.25f * MathF.Max(1f, MathF.Cbrt(own / 20f));
    static float GatherOf(float own, float loaded) => MathF.Max(StopOf(own), MathF.Min(4f, StopOf(own) * loaded / own));

    /// <summary>A frigate's weight, tonnes.</summary>
    const float Heavy = 3700f;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;
    Vector3 _sky;

    /// <summary>One turn: the craft's own mass and with all it carries, its gyros' torque over its own, the rate it reached, the seconds it took to gather, to stop, and the degrees it turned on.</summary>
    readonly record struct Turned(string Name, float Own, float Tonnes, float Raw, float Rate, float Gather, float Stop, float On)
    {
        public float Want => MathF.Min(Raw, Top);
        public float Due => GatherOf(Own, Tonnes);
        public override string ToString() => $"{Name} {Own:F0} t, {Tonnes:F0} with its load: {Rate:F1} of {Want:F1}°/s, {Gather:F2} of {Due:F2} s in, {Stop:F2} s and {On:F0}° out";
    }

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is how a craft turns, never the sleeper's body");
        _game.Mode = GameMode.Creative;
        foreach (int x in Harness.Noon(Zone)) yield return x;
        _sky = _game.Start + Vector3.Up * 250f;

        if (Arg("film") is { } film)
        {
            foreach (int x in Film(Arg("plan") is { } own ? Load(own) : Hull(2), film)) yield return x;
            yield break;
        }

        var stock = new List<Turned>();
        foreach (string file in System.IO.Directory.GetFiles(GameData.Own("data/blueprints"), "*.gbp").OrderBy(f => f, StringComparer.Ordinal))
        {
            Structure s = Load(file);
            if (s.Mode != CoreMode.Flight) { GD.Print($"  ({s.Name}: in {s.Mode} Mode, not flown here)"); continue; }
            foreach (int x in Fly(s, t => stock.Add(t))) yield return x;
        }
        string said = string.Join("; ", stock);
        Check(stock.Count >= 3 && stock.All(t => MathF.Abs(t.Rate - t.Want) < 0.5f), $"every stock craft flies its turn at what its gyros give for its mass, up to one top rate ({said})");

        Turned one = default, two = default;
        foreach (int x in Fly(Hull(1), t => one = t)) yield return x;
        foreach (int x in Fly(Arg("plan") is { } plan ? Load(plan) : Hull(2), t => two = t, onBow: true)) yield return x;
        Check(one.Tonnes > 0.9f * Heavy && MathF.Abs(one.Rate - one.Want) < 0.5f && MathF.Abs(two.Rate - two.Want) < 0.5f && two.Rate > one.Rate + 20f,
            $"a second T3 gyro turns a ship of a frigate's weight faster ({one}; {two})");

        var all = stock.Append(one).Append(two).ToList();
        said = string.Join("; ", all);
        Check(all.All(t => MathF.Abs(t.Gather - t.Due) < 0.06f), $"a heavier craft takes longer to gather into its turn ({said})");
        Check(all.All(t => MathF.Abs(t.Stop - t.Gather) < 0.06f), $"and as long to come out of it once the stick is let go ({said})");

        foreach (int x in HalfTurn(Hull(2))) yield return x;

        // Loaded: the densest ore and the densest thing there is, as much as each holds; then a carrier with three full craft parked on her.
        var full = new List<Turned>();
        foreach (string file in System.IO.Directory.GetFiles(GameData.Own("data/blueprints"), "*.gbp").OrderBy(f => f, StringComparer.Ordinal).Concat(Arg("plan") is { } big ? new[] { big } : Array.Empty<string>()))
            foreach (string load in new[] { "iron-ore", "combat-plate" })
                if (Load(file) is { Mode: CoreMode.Flight } s)
                    foreach (int x in Fly(s, t => full.Add(t with { Name = $"{t.Name} full of {load}" }), load: load)) yield return x;
        said = string.Join("; ", full);
        Check(full.Count >= 6 && full.All(t => t.Tonnes > 1.05f * t.Own && MathF.Abs(t.Rate - t.Want) < 0.5f) && full.Count(t => t.Tonnes > 2f * t.Own) >= 3, $"a full hold never slows a craft's turn ({said})");
        Check(full.All(t => MathF.Abs(t.Gather - t.Due) < 0.08f && t.Gather < 4.05f), $"it gathers into its turn longer by the weight it took on, four seconds at most ({said})");
        Check(full.All(t => MathF.Abs(t.Stop - StopOf(t.Own)) < 0.08f), $"let go, it comes out of its turn as soon as it does empty, whatever it holds ({said})");
        GD.Print($"  (over 4 s to gather: {string.Join("; ", full.Where(t => t.Gather > 4f).Select(t => $"{t.Name} {t.Gather:F1} s"))})");

        Turned laden = default;
        foreach (int x in Fly(Hull(2), t => laden = t, parked: 3)) yield return x;
        Check(laden.Tonnes > laden.Own + 300f && MathF.Abs(laden.Rate - two.Rate) < 0.5f && MathF.Abs(laden.Gather - laden.Due) < 0.08f && MathF.Abs(laden.Stop - StopOf(laden.Own)) < 0.08f && laden.Gather > two.Gather + 0.1f,
            $"three full craft parked on a carrier never slow her turn, and she gathers into it longer by their weight ({laden}; without them {two})");
        Structure small = Load(GameData.Own("data/blueprints/shuttle.gbp"));
        foreach (int x in HalfTurn(small, "combat-plate")) yield return x;
    }

    Structure Load(string file)
    {
        Structure s = Blueprint.Load(System.IO.File.ReadAllText(file), Zone.Data.Catalogue, out var errors);
        return s != null && errors.Count == 0 ? s : throw new InvalidOperationException($"SET-UP MISS: {file} doesn't load: {string.Join("; ", errors)}");
    }

    static Int3 P(int x, int y, int z) => new(x, y, z);

    /// <summary>A plain hull a frigate's length and weight, 9 wide and 116 long, its devices on its deck: a core, a chair, a generator, a capacitor and so many T3 gyros.</summary>
    Structure Hull(int gyros)
    {
        var d = new Designer(Zone.Data.Catalogue, $"Hull with {gyros} T3 gyro{(gyros == 1 ? "" : "s")}", CoreMode.Flight);
        d.Fill(P(-4, 0, -58), P(4, 0, 57), "iron-plated");
        d.Put("core", P(0, 1, 0));
        d.Put("command-chair", P(0, 1, -3));
        d.Put("generator-t3", P(-1, 1, 8));
        d.Put("capacitor-t3", P(-1, 1, 16));
        for (int k = 0; k < gyros; k++) d.Put("gyro-t3", P(-1, 1, 24 + 5 * k));
        for (int y = -1; y > -40 && Tonnes(d.S) < Heavy; y--) d.Fill(P(-4, y, -58), P(4, y, 57), "iron-plated");
        d.S.DirtyChunks.Clear();
        return d.S;
    }

    static float Tonnes(Structure s) => (float)StructureStats.Compute(s).Mass;

    /// <summary>A craft put in the air (STAGING: held at its spot, so that only its turn is flown), powered and full; nobody aboard.</summary>
    IEnumerable<int> Up(Structure plan, Action<Vessel> up, string load = null)
    {
        Vessel v = Vessel.Spawn(Zone, TestRows.Ours(plan), _sky.ToNumerics(), 0f, landed: false);
        v.PowerOn = true;
        v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 200);
        if (load != null) v.Storage.Add(load, int.MaxValue / 4);
        for (int i = 0; i < 90; i++) { Hang(v); yield return 0; }
        if (v.Stats == null) throw new InvalidOperationException($"SET-UP MISS: the {v.Name} has no handling");
        up(v);
    }

    void Hang(Vessel v)
    {
        v.Body.InParentPosition = _sky.ToNumerics();
        v.Body.InParentVelocity = N.Vector3.Zero;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
    }

    /// <summary>So many Shuttles, their holds full of ore, let down onto a hull's bare foredeck, one behind the other, until each is parked on it.</summary>
    IEnumerable<int> Park(Vessel host, int craft, List<Vessel> parked)
    {
        for (int k = 0; k < craft; k++)
        {
            Structure plan = Load(GameData.Own("data/blueprints/shuttle.gbp"));
            var (lo, _) = plan.Bounds();
            N.Vector3 at = StructureBridge.CellCenter(host.Structure, P(0, 1, -48 + 17 * k)) + N.Vector3.UnitY * (1.5f - lo.Y);
            Vessel v = Vessel.Spawn(Zone, TestRows.Ours(plan), host.ToWorld(at).ToNumerics(), 0f, landed: true);
            v.Storage.Add("iron-ore", int.MaxValue / 4);
            parked.Add(v);
        }
        int t = 0;
        for (; t < 900 && (t < 120 || !parked.All(v => v.Body.ParkedOn == host.Body)); t++) { Hang(host); yield return 0; }
        if (!parked.All(v => v.Body.ParkedOn == host.Body)) throw new InvalidOperationException($"SET-UP MISS: {parked.Count(v => v.Body.ParkedOn == host.Body)} of {craft} craft came to rest on the {host.Name}'s deck");
        GD.Print($"  ({craft} full craft parked on the {host.Name} after {t} ticks: {host.Body.Carried / 1000f:F0} t)");
    }

    /// <summary>The stick held over until it turns steadily, then let go until it lies still, read from the craft's own attitude tick by tick.</summary>
    IEnumerable<int> Fly(Structure plan, Action<Turned> turned, bool onBow = false, string load = null, int parked = 0)
    {
        Vessel v = null;
        foreach (int x in Up(plan, up => v = up, load)) yield return x;
        var riders = new List<Vessel>();
        if (parked > 0) foreach (int x in Park(v, parked, riders)) yield return x;
        float torque = v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).Function == "gyro").Sum(b => v.Structure.TypeOf(b.block).Torque), tonnes = (v.Body.Mass + v.Body.Carried) / 1000f, own = (float)StructureStats.Compute(v.Structure).BlockMass;
        GD.Print($"  ({v.Structure.Name}: {v.Structure.Count} blocks, {tonnes:F0} t, its gyros {torque:F0}; its console: \"{v.Stats.TurnText}\")");
        N.Vector3 bow = default;
        if (onBow)
        {
            var (lo, hi) = v.Structure.Bounds();
            Int3 tip = v.Structure.Cells().Select(c => c.pos).Where(p => p.Z <= lo.Z + 2).OrderByDescending(p => p.Y).ThenBy(p => Math.Abs(p.X)).First();
            _game.Survivor.PlaceAboard(v, StructureBridge.CellCenter(v.Structure, tip) + N.Vector3.UnitY * (0.5f * v.Structure.Grid.CellSize + 0.02f));
            for (int i = 0; i < 60; i++) { Hang(v); yield return 0; }
            bow = On(v);
            GD.Print($"  (someone stands on its bow, {bow.Length():F0} m from its middle, aboard {_game.Survivor.Aboard == v}, on their feet {_game.Survivor.Body.OnFloor})");
        }
        N.Quaternion was = v.Body.InParentRotation;
        float Rate() // degrees a second, from this tick's turn
        {
            N.Quaternion q = N.Quaternion.Normalize(v.Body.InParentRotation * N.Quaternion.Conjugate(was));
            was = v.Body.InParentRotation;
            return 2f * MathF.Atan2(new N.Vector3(q.X, q.Y, q.Z).Length(), MathF.Abs(q.W)) * 180f / MathF.PI * 60f;
        }
        float rate = 0f, best = 0f, on = 0f, slid = 0f, health = (float)_game.Suit.HealthShare;
        int gather = 0, stop = 0;
        var rates = new List<float>();
        int over = Math.Max(240, (int)(60f * GatherOf(own, tonnes)) + 90);
        for (int i = 0; i < over; i++) { Hang(v); v.Flight.Input = PilotInput.Hands(Vector3.Zero, new Vector3(0f, 1f, 0f)); yield return 0; rates.Add(rate = Rate()); if (onBow) slid = MathF.Max(slid, N.Vector3.Distance(On(v), bow)); }
        best = rates.Skip(over - 60).Average();
        gather = rates.FindIndex(r => r >= 0.995f * best) - rates.FindIndex(r => r > 0.05f) + 1;
        for (; stop < over && rate > 0.05f; stop++) { Hang(v); v.Flight.Input = PilotInput.LetGo; yield return 0; on += (rate = Rate()) / 60f; if (onBow) slid = MathF.Max(slid, N.Vector3.Distance(On(v), bow)); }
        turned(new Turned(v.Structure.Name, own, tonnes, torque / own, best, gather / 60f, stop / 60f, on));
        if (onBow)
            Check(_game.Survivor.Aboard == v && slid < 0.5f && _game.Suit.HealthShare >= health - 0.001,
                $"whoever stands on a long ship's bow stays there through a turn at full rate, unhurt ({bow.Length():F0} m from its middle, at {best * MathF.PI / 180f * bow.Length():F0} m/s; moved {slid:F2} m on it at most; aboard {_game.Survivor.Aboard == v}, health {_game.Suit.HealthShare:P0})");
        _game.Survivor.PlaceOutside((_game.Start + Vector3.Up * 0.5f).ToNumerics());
        foreach (Vessel r in riders) Zone.Remove(r);
        Zone.Remove(v);
        for (int i = 0; i < 20; i++) yield return 0;
    }

    /// <summary>Where they stand on a craft, in its own frame.</summary>
    N.Vector3 On(Vessel v) => v.Body.InParentToLocal(_game.Survivor.WorldFeet.ToNumerics());

    /// <summary>Half a turn by its pilot's hands on the stick.</summary>
    IEnumerable<int> HalfTurn(Structure plan, string load = null)
    {
        Vessel v = null;
        foreach (int x in Up(plan, up => v = up, load)) yield return x;
        if (!_game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the {v.Name}");
        for (int i = 0; i < 30; i++) { Hang(v); yield return 0; }
        Vector3 nose = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation).ToGodot(), right = nose.Cross(Vector3.Up).Normalized(), want = nose.Rotated(Vector3.Up, -3.1f);
        float past = 0f, took = 0f;
        int t = 0;
        foreach (int x in Play.Drive.Pilot.TurnTo(v, want, Vector3.Up, 1.5f, 20f))
        {
            Hang(v);
            yield return x;
            t++;
            Vector3 now = N.Vector3.Transform(-N.Vector3.UnitZ, v.Body.InParentRotation).ToGodot();
            float off = Mathf.RadToDeg(now.AngleTo(want));
            if (off > 3f) took = t / 60f;
            if (t > 60 && now.Cross(want).Y > 0f && off < 90f) past = MathF.Max(past, off); // (it turns to the right: past it, the heading lies to the left)
        }
        if (load == null)
            Check(past < 3f && took is > 1f and < 8f, $"flown by its pilot, half a turn of a ship of a frigate's weight ends on its heading and doesn't swing past it ({past:F1}° past at most, within 3° after {took:F1} s)");
        else
            Check(past < 3f && took is > 1f and < 12f, $"with a full hold too, its pilot's half turn ends on its heading ({v.Name}, {v.Body.Mass / 1000f:F0} t full of {load}: \"{v.Stats.TurnText}\", {past:F1}° past at most, within 3° after {took:F1} s)");
        _game.Survivor.StandUp();
        Zone.Remove(v);
        yield return 0;
    }
}
