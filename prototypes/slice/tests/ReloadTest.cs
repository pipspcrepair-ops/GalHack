using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Arms;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A reload lowers the hand and the gun off the screen (T7.34, owner, 24 Dec: "the hand and gun should be lowered off screen for the reload, rather than
/// the tilt in hand we have now"). On a fresh random world, the quickest reload, a middling and the slowest, a long barrel and a gun loaded round by
/// round, at the narrowest, the ordinary and the widest field of view: nothing of hand or gun is in the view in the middle of the reload, both are back
/// as the gun can fire, and the reload lasts what it did. A swap leaves the next gun up; a shell gun cut short fires from up in view.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/ReloadTest.tscn [-Extra '--seed=N'] (<c>--shots=DIR</c>, windowed: a strip of each reload)
/// </summary>
public partial class ReloadTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    Game.Game _game;
    Driver _drive;

    static readonly string[] Guns = { "pump-scattergun", "tack-pistol", "line-rifle", "shoulder-tube", "ball-musket" };

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        (_game, _drive) = (Play.Game, Play.Drive);
        Quiet(_game);
        Harness.Spare(_game, "the subject is the hand, not the body");
        if (Arg("shots") is string dir)
        {
            foreach (int x in Pictures(dir)) yield return x;
            yield break;
        }
        foreach (float fov in new[] { GameSettings.MinFov, 75f, GameSettings.MaxFov })
        {
            Look(fov);
            foreach (string id in Guns) foreach (int x in Reloaded(id, fov)) yield return x;
        }
        Look(75f);
        foreach (int x in Swapped()) yield return x;
        foreach (int x in CutShort()) yield return x;
        _game.QueueFree();
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    void Look(float fov)
    {
        _game.Settings.Fov = fov;
        _game.Camera.Fov = fov;
    }

    /// <summary>The gun in hand, its magazine short of full by as much as it can be, with plenty to load.</summary>
    Gun Arm(string id, int slot = 0)
    {
        WeaponDef d = _game.Arms.Table.Get(id);
        PlayerInventory pack = _game.Pack;
        if (pack[d.Item] < 1) pack.Storage.Add(d.Item, 1);
        for (int i = 0; i < pack.Grid.Count; i++)
            if (i == slot || pack.Grid[i].Item == d.Item) (pack.Grid[i].Item, pack.Grid[i].Count) = (null, 0);
        (pack.Grid[slot].Item, pack.Grid[slot].Count) = (d.Item, 1);
        foreach (WeaponDef m in d.Modes)
            if (m.Ammo != d.Item && pack[m.Ammo] < 20) pack.Storage.Add(m.Ammo, 20);
        pack.Grid.Reconcile();
        pack.Selected = slot;
        return _game.Local.Guns.GunFor(d);
    }

    /// <summary>How far into the view the highest point of hand or gun reaches: 0 at its lower edge, below 0 none of it is seen; and whether the muzzle's end is in it.</summary>
    float Seen()
    {
        Camera3D cam = _game.Camera;
        float slope = MathF.Tan(Mathf.DegToRad(cam.Fov) * 0.5f), high = float.NegativeInfinity;
        Transform3D view = cam.GlobalTransform.AffineInverse();
        foreach (Node n in _game.Hands.FindChildren("*", "MeshInstance3D", true, false))
        {
            var m = (MeshInstance3D)n;
            if (!m.IsVisibleInTree()) continue;
            Aabb box = m.Mesh.GetAabb();
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = view * m.GlobalTransform * box.GetEndpoint(i);
                if (p.Z < -cam.Near) high = MathF.Max(high, 1f + p.Y / (-p.Z * slope));
            }
        }
        return high;
    }

    IEnumerable<int> Reloaded(string id, float fov)
    {
        Gun gun = Arm(id);
        gun.LoadNow();
        foreach (int x in _drive.Wait(20)) yield return x;
        float up = Seen(), lowered = _game.Hands.Lowered;
        foreach (int x in Emptied(gun)) yield return x;
        if (!gun.Reloading && !gun.StartReload()) throw new InvalidOperationException($"SET-UP MISS: the {id} has nothing to load");
        int ticks = 0, hidden = 0, mid = 0, first = -1, last = 0, rounds = gun.Def.ReloadEach ? gun.Def.Magazine - gun.Loaded : 1;
        float most = float.NegativeInfinity, all = gun.Def.Reload * rounds, way = MathF.Min(0.25f, gun.Def.Reload * 0.4f);
        while (gun.Reloading && ticks < 1200)
        {
            yield return 0;
            ticks++;
            float t = ticks / 60f, now = Seen();
            if (now < 0f)
            {
                hidden++;
                if (first < 0) first = ticks;
                last = ticks;
            }
            if (t < way + 0.05f || t > all - way - 0.05f) continue;
            mid++;
            most = MathF.Max(most, now);
        }
        foreach (int x in _drive.Wait(1)) yield return x;
        float back = _game.Hands.Lowered;
        Check(up > 0.1f && lowered == 0f && mid > 0 && most < 0f && hidden > mid / 2,
            $"{id} at {fov:F0} degrees: nothing of hand or gun is in the view in the middle of its reload (up it stands {up:F2} of half the view high; lowered {most:F2} at the most over {mid} ticks; out of sight from {first / 60f:F2} to {last / 60f:F2} s of {ticks / 60f:F2})");
        Check(back < 0.02f && MathF.Abs(ticks / 60f - all) < 0.06f + 0.02f * rounds,
            $"{id} at {fov:F0} degrees: it is back up as the gun can fire, after the reload's own time ({back * 100f:F1} cm down, {ticks / 60f:F2} s for {all:F2})");
    }

    /// <summary>Fired by its own trigger till its magazine is empty, or for a second.</summary>
    IEnumerable<int> Emptied(Gun gun)
    {
        for (int i = 0; i < 240 && gun.Loaded > 0 && !gun.Reloading; i++)
        {
            gun.Tick(1f / 60f, i % 2 == 0, i % 2 == 0, out _);
            if (i % 8 == 7) yield return 0;
        }
        foreach (int x in _drive.Wait(1)) yield return x;
    }

    IEnumerable<int> Swapped()
    {
        Arm("tack-pistol", 1).LoadNow();
        Gun slow = Arm("ball-musket");
        foreach (int x in Emptied(slow)) yield return x;
        if (!slow.Reloading) slow.StartReload();
        foreach (int x in _drive.Wait(60)) yield return x;
        bool was = slow.Reloading && Seen() < 0f;
        _game.Pack.Selected = 1;
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(was && _game.Hands.Gun?.Id == "tack-pistol" && _game.Hands.Lowered == 0f && Seen() > 0.1f,
            $"a reload cut short by a swap leaves the next gun up (lowered before {was}, then the {_game.Hands.Gun?.Id} {_game.Hands.Lowered * 100f:F0} cm down)");
        foreach (int x in _drive.Wait(20)) yield return x;
    }

    IEnumerable<int> CutShort()
    {
        Gun gun = Arm("pump-scattergun");
        foreach (int x in Emptied(gun)) yield return x;
        if (!gun.Reloading) gun.StartReload();
        for (int i = 0; i < 300 && gun.Loaded < 2; i++) yield return 0;
        float down = Seen(), rise = 0f;
        int fired = gun.ShotsFired;
        Vector3 tip = Vector3.Zero;
        _game.Controls.PrimaryPressed = _game.Controls.Primary = true;
        for (int i = 0; i < 6; i++)
        {
            yield return 0;
            if (gun.ShotsFired == fired || tip != Vector3.Zero) continue;
            _game.Controls.Primary = false;
            tip = _game.Hands.BarrelTip ?? Vector3.Zero;
            Vector3 p = _game.Camera.GlobalTransform.AffineInverse() * tip;
            rise = p.Z < 0f ? 1f + p.Y / (-p.Z * MathF.Tan(Mathf.DegToRad(75f) * 0.5f)) : -1f;
        }
        _game.Controls.Primary = false;
        foreach (int x in _drive.Wait(4)) yield return x;
        Check(down < 0f && gun.ShotsFired == fired + 1 && rise > 0f && _game.Hands.Lowered < 0.02f,
            $"a shell gun cut short fires at once, from where its muzzle stands up in view, and is up ({gun.ShotsFired - fired} shot, its flash {rise:F2} up the lower half, {_game.Hands.Lowered * 100f:F1} cm down after)");
    }

    IEnumerable<int> Pictures(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (int x in HighSun(_drive)) yield return x;
        foreach (var (id, fov) in new[] { ("pump-scattergun", 75f), ("line-rifle", 75f), ("ball-musket", GameSettings.MaxFov) })
        {
            Look(fov);
            Gun gun = Arm(id);
            foreach (int x in _drive.Wait(20)) yield return x;
            foreach (int x in Emptied(gun)) yield return x;
            if (!gun.Reloading) gun.StartReload();
            float all = gun.Def.Reload * (gun.Def.ReloadEach ? gun.Def.Magazine - gun.Loaded : 1);
            int shot = 0;
            float[] at = { 0f, 0.07f, 0.13f, 0.2f, all * 0.5f, all - 0.17f, all - 0.1f, all + 0.05f };
            for (int t = 0; shot < at.Length && t < 600; t++)
            {
                if (t / 60f >= at[shot])
                {
                    Image image = GetViewport().GetTexture().GetImage();
                    image.Resize(480, 270);
                    image.SavePng(Path.Combine(dir, $"{id}-{shot++}.png"));
                }
                yield return 0;
            }
        }
    }

    IEnumerable<int> HighSun(Driver drive)
    {
        Harness.TimeOfDay(_game.Zone, 0.5f);
        foreach (int x in drive.Wait(30)) yield return x;
    }
}
