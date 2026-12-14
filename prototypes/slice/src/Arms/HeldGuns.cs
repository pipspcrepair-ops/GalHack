using System;
using System.Collections.Generic;
using GalHack.Arms;
using GalHack.Items;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Vessels;

namespace Slice.Arms;

/// <summary>
/// A sleeper's own weapons in hand: each gun's magazine, mode and charge, kept with them wherever they go, and the trigger as they
/// hold it. What a gun fires goes out through the arms of the world they are in (<see cref="Surface.SurfaceZone.Arms"/>), read on
/// every shot, so a jump never leaves a gun or its loaded rounds behind.
/// </summary>
public sealed class HeldGuns
{
    readonly Sleeper _by;
    readonly Dictionary<string, Gun> _guns = new(StringComparer.Ordinal);
    readonly List<SharedStorage> _nearby = new();
    float _swingIn;

    public HeldGuns(Sleeper by) => _by = by;

    /// <summary>The arms of the world the sleeper is in now.</summary>
    ArmsHost Arms => _by.Body.Zone.Arms;
    Game.Game Game => _by.Body.Zone.Game;

    /// <summary>The gun in their hands now, or null.</summary>
    public Gun InHand { get; private set; }

    /// <summary>Their gun for a weapon (made the first time; its magazine stays with it).</summary>
    public Gun GunFor(WeaponDef def)
    {
        if (_guns.TryGetValue(def.Item, out Gun gun)) return gun;
        gun = new Gun(def);
        bool self = def.Ammo == def.Item; // a mine is its own ammo: each throw takes one from the stack
        ItemCatalogue items = _by.Body.Zone.Data.Items;
        gun.RoundsOf = id => items.TryGet(id, out ItemDef it) && it.Rounds > 0 ? it.Rounds : 1;
        if (self)
        {
            gun.Take = (id, n) => Math.Min(n, Math.Max(0, _by.Pack[id] - gun.Loaded));
            gun.Available = id => Math.Max(0, _by.Pack[id] - gun.Loaded);
        }
        else
        {
            gun.Take = (id, n) => _by.Pack.TakeAmmo(id, n, Nearby());
            gun.Available = Available;
        }
        gun.Did += (e, n) => OnGun(gun, e, n);
        _guns[def.Item] = gun;
        return gun;
    }

    /// <summary>
    /// One tick with a weapon in their hands: the trigger held or not, pressed on this tick. It fires what the gun says, from the
    /// barrel tip toward what the crosshair is on.
    /// </summary>
    public void Hold(float dt, string itemId, bool held, bool pressed)
    {
        ArmsHost arms = Arms;
        WeaponDef def = arms.Table.OfItem(itemId);
        if (def == null) { Idle(dt); return; }
        if (def.Delivery == Delivery.Strike)
        {
            // A hand weapon: no rounds, a blow as often as its rate lets, from the eye along the look.
            Idle(dt);
            _swingIn -= dt;
            if (!pressed || _swingIn > 0f) return;
            _swingIn = def.SecondsPerShot;
            arms.Swing(def, _by.Body.WorldEye(), _by.Body.WorldLook(), _by);
            return;
        }
        Gun gun = GunFor(def);
        if (InHand != gun) InHand?.Tick(dt, false, false, out _); // the one put away lets go of its trigger
        InHand = gun;
        if (pressed && gun.Def.Placed != null && arms.Pool.Placed(gun.Def) >= gun.Def.Placed.Limit)
        {
            arms.Refused++;
            Game.Say($"PLACED · {gun.Def.Placed.Limit}/{gun.Def.Placed.Limit}", Tones.Caution);
            pressed = false;
        }
        int shots = gun.Tick(dt, held, pressed, out int stage);
        if (shots > 0) arms.Fire(_by, gun.Def, shots, stage);
    }

    /// <summary>No weapon in hand (or hands busy): a charge in progress is let go without firing.</summary>
    public void Idle(float dt)
    {
        if (InHand == null) return;
        InHand.Tick(dt, false, false, out _);
        InHand = null;
    }

    public void Reload() => InHand?.StartReload();

    public void NextMode()
    {
        if (InHand == null || InHand.Base.Modes.Count < 2) return;
        InHand.NextMode();
        Game.Say($"{InHand.Base.Name} · {InHand.Def.Mode}", Tones.Text);
    }

    /// <summary>Ammo containers in reach, nearest first: the linked structures' storage.</summary>
    IEnumerable<SharedStorage> Nearby()
    {
        _nearby.Clear();
        foreach (Vessel v in Game.CoresInReach) _nearby.Add(v.Storage);
        return _nearby;
    }

    /// <summary>Ammo items within reach: their own, then the gun's origin (a remote slot's), then what's in the containers in range.</summary>
    int Available(string id)
    {
        PlayerInventory pack = _by.Pack;
        int n = pack[id];
        if (pack.OnRemoteBar && pack.HandRemote is RemoteSlot r && pack.InRange(r.Source)) n += r.Source.Count(id);
        foreach (Vessel v in Game.CoresInReach)
            if (v.Storage != pack.Storage && pack.InRange(v.Storage) && !(pack.HandRemote?.Source == v.Storage && pack.OnRemoteBar)) n += v.Storage.Count(id);
        return n;
    }

    /// <summary>The gun's own sounds, from their muzzle in the world they are in.</summary>
    void OnGun(Gun gun, GunEvent e, int n)
    {
        ArmsHost arms = Arms;
        Vector3 at = arms.Muzzle(_by);
        WeaponDef d = gun.Def;
        switch (e)
        {
            case GunEvent.Fired:
                if (d.Ammo == d.Item) _by.Pack.Remove(d.Item, n); // it is what was thrown
                break;
            case GunEvent.Dry: arms.Sounds.Play(d, VoiceKind.Mechanism, at, 1.7f, -10f); break;
            case GunEvent.Pumped: arms.Sounds.Play(d, VoiceKind.Mechanism, at); break;
            case GunEvent.ReloadStarted: arms.Sounds.Play(d, VoiceKind.Reload, at); break;
            case GunEvent.ReloadRound: arms.Sounds.Play(d, VoiceKind.Mechanism, at, 1.3f, -8f); break;
            case GunEvent.Stage: arms.Sounds.Play(d, VoiceKind.Stage, at, 1f + 0.18f * n); break;
            case GunEvent.ModeChanged: arms.Sounds.Play(d, VoiceKind.Mechanism, at, 1.2f, -6f); break;
        }
    }
}
