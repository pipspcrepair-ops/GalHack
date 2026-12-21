using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using GalHack.Physics.Engine;
using Slice.Vessels;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// --view=bubbles: the shield bubbles as the owner settled them, 21 Dec (7e). A keel in the air with a T1 generator, seen from beside it:
/// its bubble at full, half and near-empty health (1 to 3); then shot down, white and breaking into shards, every sixth frame till they
/// are gone (4-shot-NN); then a second keel brought up beside it, the two bubbles growing (from 60% of their size) until they touch, frame
/// by frame, and both shattering (5-touch-NN); and one switched off, fading with no shards (6-off-NN).
/// --dir=DIR is the folder.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> BubblesView()
    {
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Harness.TimeOfDay(_game.Zone, Num("time", 0.3));
        string dir = _args.GetValueOrDefault("dir", "bubbles");
        Directory.CreateDirectory(dir);
        _game.Visor.Visible = false;
        _game.Pack.Selected = 8; // an empty hand
        Vector3 ground = Play.FlatSpot(_game.Survivor.WorldFeet, 40f, span: 30f);
        Vector3 up = ground + Vector3.Up * 16f;
        Vessel v = PowerTest.Keel(_game, up, 8, ("shield-t1", 4));
        ShieldBubble b() => v.Power.Bubbles.FirstOrDefault();
        Vector3 centre = v.ToWorld(b().Centre);
        foreach (int x in StandAndLook(centre + new Vector3(26f, 0f, 14f), centre)) yield return x;
        foreach (int x in _drive.Wait(240)) yield return x;
        System.Numerics.Vector3 face = (centre + (_game.Camera.GlobalPosition - centre).Normalized() * 12f).ToNumerics();

        // Its health shown: full, half, near empty.
        foreach (var (name, left) in new[] { ("1-full", 1.0), ("2-half", 0.5), ("3-near-empty", 0.06) })
        {
            v.Power.ShieldHp = v.Power.ShieldMaxHp; // STAGING: whole, then drained by a hit to so much
            v.Hits.Absorb(b(), (float)(b().Block.Hp * (1 - left)), face);
            foreach (int x in _drive.Wait(60)) yield return x; // (the ripple gone, so the picture shows the health alone)
            v.Power.ShieldHp = v.Power.ShieldMaxHp * left; // (what it refilled meanwhile taken back)
            foreach (int x in Shot(Path.Combine(dir, name + ".png"))) yield return x;
        }

        // Shot down: the frame before, then each frame of its burst.
        v.Power.ShieldHp = v.Power.ShieldMaxHp;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in Frames(dir, "4-shot", 0, 1)) yield return x;
        v.Hits.Absorb(b(), (float)b().Block.Hp + 10f, face);
        foreach (int x in Frames(dir, "4-shot", 1, 96, every: 6)) yield return x; // (the white, then its shards' flight till they are gone)
        foreach (var (id, n) in v.Hits.RepairBill(new Int3(0, 1, 4))) v.Storage.Add(id, n);
        v.Hits.Repair(new Int3(0, 1, 4));
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(240)) yield return x;

        // Touching: a second keel beside it, both growing until they touch, every frame of the last of it and the burst.
        v.SetSystem(StructureBar.Shields, false);
        foreach (int x in _drive.Wait(40)) yield return x;
        Vessel other = PowerTest.Keel(_game, up + new Vector3(0f, 0f, -21f), 8, ("shield-t1", 4));
        other.SetSystem(StructureBar.Shields, false);
        foreach (int x in _drive.Wait(5)) yield return x;
        v.SetSystem(StructureBar.Shields, true);
        other.SetSystem(StructureBar.Shields, true);
        int n0 = 0;
        for (int t = 0; t < 400 && (v.Power.Bubbles.Count > 0 && !v.Power.Bubbles[0].Fried); t++)
        {
            if (b() is { Size: > 0.6 }) { foreach (int x in Frames(dir, "5-touch", n0, 1)) yield return x; n0++; }
            else yield return 0;
        }
        foreach (int x in Frames(dir, "5-touch", n0, 96, every: 6)) yield return x;
        _game.Zone.Remove(other);

        // Switched off: it fades, no white.
        foreach (var (id, n) in v.Hits.RepairBill(new Int3(0, 1, 4))) v.Storage.Add(id, n);
        v.Hits.Repair(new Int3(0, 1, 4));
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(240)) yield return x;
        v.SetSystem(StructureBar.Shields, false);
        foreach (int x in Frames(dir, "6-off", 0, 120, every: 12)) yield return x; // (the whole fade)
        _game.Zone.Remove(v);
    }

    /// <summary>So many frames saved as they are drawn, numbered from <paramref name="first"/>, every <paramref name="every"/>th one.</summary>
    IEnumerable<int> Frames(string dir, string name, int first, int count, int every = 1)
    {
        for (int i = 0; i < count; i++)
        {
            yield return 0;
            if (i % every == 0) _game.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"{name}-{first + i:00}.png"));
        }
    }
}
