using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Planets.Look;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Player;
using Slice.Surface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Shots damage everything (owner, 17 Nov 2026; 29 Dec, of a crystal a ship's laser had shot six times: "an invincible crystal that doesn't take
/// damage from weapons fire?"): on a fresh random world a hand gun, a ship's gatling and a ship's laser each wear a rock and a crystal by the same
/// share of a round a tree takes, and shoot it away in the end; a round in a tree's limb wears its tree; and a hull still meets a rock as what
/// never gives way. A world with no crystal near its start says so by name at the end.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/ShotRockTest.tscn [-Extra '--seed=N','--type=TYPE','--pictures=folder' -Window]
/// </summary>
public partial class ShotRockTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    static readonly string[] Guns = { "line-rifle", "mount-gatling", "mount-laser" };

    /// <summary>How far from what it is fired at a gun stands, m.</summary>
    const float Off = 6f;

    readonly string _pictures = Arg("pictures");
    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    /// <summary>A part of a plant or a rock to fire at: whose it is, a point in it, and where a gun stands with nothing between.</summary>
    readonly record struct Mark(TerrainStreamer.PlantSighting Of, Vector3 At, Vector3 From);

    static bool Rock(FloraSolid s) => s.Kind is Flora.Rock or Flora.LavaRock;
    static bool Crystal(FloraSolid s) => s.Kind is Flora.Crystal or Flora.IceShard;
    static bool Limb(FloraSolid s) => TreeFx.IsTree(s.Kind) && s.IsTrunk && !s.Fellable;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        var skipped = new List<string>();
        foreach (var (what, which) in new (string, Func<FloraSolid, bool>)[] { ("rock", Rock), ("crystal", Crystal) })
        {
            int shot = 0;
            foreach (string gun in Guns)
            {
                Mark? found = null;
                foreach (int x in Seek(which, m => found = m)) yield return x;
                if (found is not { } mark) break;
                shot++;
                foreach (int x in Break(what, gun, mark)) yield return x;
            }
            if (shot < Guns.Length) skipped.Add($"{what}: {shot} of {Guns.Length} guns fired, no other stands near the start");
        }
        Mark? limb = null;
        foreach (int x in Seek(Limb, m => limb = m)) yield return x;
        if (limb is { } branch) foreach (int x in Limbed(branch)) yield return x;
        else skipped.Add("limb: no tree with one stands near the start");
        foreach (string s in skipped) GD.Print($"SKIPPED {s}");
    }

    /// <summary>A gun's row, held or mounted on a ship.</summary>
    WeaponDef Row(string gun) => Zone.Data.Arms.All.Concat(Zone.Data.Mounts.All).First(w => w.Id == gun);

    /// <summary>One gun at one rock or crystal, round after round until it is gone.</summary>
    IEnumerable<int> Break(string what, string gun, Mark mark)
    {
        WeaponDef d = Row(gun);
        long id = mark.Of.Id;
        float max = Zone.PlantMax(mark.Of), round = d.Damage * d.Blocks * Zone.Data.Arms.Rules.PlantRound;
        Part(mark, out Rid body, out int shape);
        bool gives = Zone.TreeAt((body, shape), out _);
        Check(!gives, $"a hull meets a {what} as what never gives way ({mark.Of.Kind}, {max:F0} hit points)");
        foreach (int x in Picture($"{what}-{gun}-before", mark)) yield return x;
        int most = 6 + 6 * Mathf.CeilToInt(max / round), fired = 0, first = 0;
        float left = max;
        while (fired < most && !Zone.Gone(id))
        {
            WorldFire.Fire(_game, d, mark.From, mark.At);
            fired++;
            for (int t = 0; t < 8; t++) yield return 0;
            if (first == 0 && (Zone.Gone(id) || Zone.PlantHealth(mark.Of).Hp < max)) (first, left) = (fired, Zone.Gone(id) ? 0f : Zone.PlantHealth(mark.Of).Hp);
        }
        Check(first > 0 && Mathf.Abs(left - Mathf.Max(0f, max - round)) < 0.01f * max + 0.01f,
            $"a round takes a {what}'s hit points by the share a tree takes ({gun}, {mark.Of.Kind}: {(first == 0 ? $"none of {fired} rounds took any" : $"round {first} left {left:F2}")} of {max:F2}, {round:F2} asked)");
        for (int t = 0; t < 180 && Part(mark, out _, out _); t++) yield return 0;
        Check(Zone.Planet.Felled.Contains(id) && !Part(mark, out _, out _),
            $"shot to nothing, a {what} is gone from the world and from a shot's way ({gun}, {mark.Of.Kind}: {(Zone.Planet.Felled.Contains(id) ? "gone" : "standing")} after {fired} rounds)");
        foreach (int x in Picture($"{what}-{gun}-after", mark)) yield return x;
    }

    /// <summary>A round in a limb: its whole tree is worn by it.</summary>
    IEnumerable<int> Limbed(Mark mark)
    {
        WeaponDef d = Row(Guns[0]);
        float max = Zone.PlantMax(mark.Of), round = d.Damage * d.Blocks * Zone.Data.Arms.Rules.PlantRound, left = max;
        int fired = 0;
        for (; fired < 12 && left >= max; fired++)
        {
            WorldFire.Fire(_game, d, mark.From, mark.At);
            for (int t = 0; t < 8; t++) yield return 0;
            left = Zone.PlantHealth(mark.Of).Hp;
        }
        Check(Mathf.Abs(left - Mathf.Max(0f, max - round)) < 0.01f * max + 0.01f, $"a round in a tree's limb wears its tree ({mark.Of.Kind}: {left:F2} of {max:F2} left after {fired} rounds, {round:F2} asked)");
    }

    /// <summary>Whether a shot along the mark's line meets its plant, and the part it meets.</summary>
    bool Part(in Mark mark, out Rid body, out int shape) => Meets(mark.From, mark.At, mark.Of.Id, null, out body, out shape);

    bool Meets(Vector3 from, Vector3 at, long id, Func<FloraSolid, bool> which, out Rid body, out int shape)
    {
        (body, shape) = (default, -1);
        if (!Zone.Look(from, (at - from).Normalized(), from.DistanceTo(at) + 1f, Mask.ShotStop, out LookHit hit) || hit.Vessel != null || hit.Collider != null) return false;
        (body, shape) = (hit.Rid, hit.Shape);
        return Zone.Streamer.SolidHit(body, shape, out FloraSolid met) && met.Id == id && (which == null || which(met));
    }

    /// <summary>
    /// The nearest of a sort still standing, clear of places, with the sleeper stood by it and a gun's line to it open: looked for round the sleeper, then
    /// at up to six spots further out from the start (set-up, printed).
    /// </summary>
    IEnumerable<int> Seek(Func<FloraSolid, bool> which, Action<Mark> found)
    {
        for (int hop = 0; hop < 7; hop++)
        {
            Vector3 feet = _game.Survivor.WorldFeet;
            var near = Zone.Streamer.SolidsNear(feet, 300f).Where(s => which(s.solid)).Select(s => (s.solid.Id, At: s.solid.Center + s.offset))
                .Where(s => !Zone.Planet.Felled.Contains(s.Id) && Zone.Places.PlaceAt(s.At) == null).GroupBy(s => s.Id).Select(g => g.First())
                .OrderBy(s => s.At.DistanceTo(feet)).Take(5).ToList();
            foreach (var (id, at) in near)
            {
                Vector3 stand = at + new Vector3(10f, 0f, 3f);
                stand.Y = Zone.Grounds.Natural(stand.X, stand.Z) + 1f;
                _game.Survivor.PlaceOutside(stand.ToNumerics());
                for (int t = 0; t < 90; t++) yield return 0;
                if (!Zone.Sighting(id, at, out TerrainStreamer.PlantSighting plant)) continue;
                for (int k = 0; k < 64; k++)
                {
                    float round = k * MathF.Tau / 16f, up = 0.1f + 0.2f * (k / 16);
                    Vector3 from = at + new Vector3(MathF.Cos(round), up, MathF.Sin(round)).Normalized() * Off;
                    if (from.Y < Zone.Grounds.Natural(from.X, from.Z) + 0.3f || !Meets(from, at, id, which, out _, out _)) continue;
                    found(new Mark(plant, at, from));
                    yield break;
                }
            }
            if (hop == 6) yield break;
            Vector3 next = Play.FlatSpot(_game.Start, 400f * (hop + 1), Rolled.Next(6));
            GD.Print($"  (set-up: the sleeper moved {next.DistanceTo(_game.Start):F0} m from the start to look further)");
            _game.Survivor.PlaceOutside((next + Vector3.Up).ToNumerics());
            for (int t = 0; t < 1200 && (t < 120 || !Zone.Streamer.Settled); t++) yield return 0;
        }
    }

    IEnumerable<int> Picture(string name, Mark mark)
    {
        if (_pictures == null || DisplayServer.GetName() == "headless") yield break;
        Vector3 eye = mark.At + (mark.From - mark.At) * 0.9f + Vector3.Up * 0.8f;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(mark.At - eye, Vector3.Up), eye);
        for (int t = 0; t < 30; t++) yield return 0;
        GetViewport().GetTexture().GetImage().SavePng($"{_pictures}/{name}.png");
        _game.FixedCamera = null;
    }
}
