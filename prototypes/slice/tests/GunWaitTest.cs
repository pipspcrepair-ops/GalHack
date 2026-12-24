using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A gun's wait runs down with the game's clock, whoever works it (T7.55): every kind of gun a structure mounts, fixed and turret, on a
/// platform of ours in the air over a fresh random world, is fired once and left alone for its own wait, nobody at its trigger; pulled again it
/// fires as a gun at rest does. One emptied and left alone has loaded itself by its reload's time. And one worked every tick keeps its own
/// rate: its wait runs down once a tick, not twice.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/GunWaitTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class GunWaitTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    Game.Game _game;
    static readonly Int3 Gun = new(0, 2, 0);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the guns, not the body");
        Catalogue cat = _game.Zone.Data.Catalogue;
        Vector3 up = _game.Survivor.WorldFeet + new Vector3(0f, 60f, 60f);
        foreach (BlockType t in cat.Types.Where(t => t != null && _game.Zone.Data.Mounts.OfItem(t.Id) is WeaponDef))
        {
            WeaponDef def = _game.Zone.Data.Mounts.OfItem(t.Id);
            Vessel v = Armed(t, def, up);
            foreach (int x in Charged(v, 20)) yield return x;
            // The first pull: how long from it to the shot is this gun's own (a plasma's builds at the muzzle first).
            var first = new int[1];
            foreach (int x in Pull(v, first)) yield return x;
            float wait = MathF.Max(def.SecondsPerShot, def.Pause);
            int rest = (int)MathF.Ceiling(wait * 60f) + 2;
            foreach (int x in Charged(v, rest)) yield return x;
            var again = new int[1];
            foreach (int x in Pull(v, again)) yield return x;
            Check(first[0] >= 0 && again[0] >= 0 && again[0] <= first[0] + 1,
                $"a {t.Id} fired once and left alone {rest / 60f:F2} s, its own wait, fires on the pull as it did at rest ({again[0]} ticks from the pull, {first[0]} the first time)");
            if (t.Id == "gun-rocket") foreach (int x in Loads(v, t, def, first[0])) yield return x;
            if (t.Id == "gun-gatling" || t.Id == "turret-minigun") foreach (int x in Keeps(v, t, def)) yield return x;
            _game.Zone.Remove(v);
            foreach (int x in Play.Drive.Wait(3)) yield return x;
        }
        _game.QueueFree();
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>A gun fired empty and left alone loads itself, and fires from the next pull as soon as it did from its first.</summary>
    IEnumerable<int> Loads(Vessel v, BlockType t, WeaponDef def, int first)
    {
        foreach (int x in Empty(v, def)) yield return x;
        int load = (int)MathF.Ceiling(def.Reload * 60f) + 3;
        foreach (int x in Charged(v, load)) yield return x;
        var loaded = new int[1];
        foreach (int x in Pull(v, loaded)) yield return x;
        Check(loaded[0] >= 0 && loaded[0] <= first + 1, $"a {t.Id} emptied and left alone {load / 60f:F1} s has loaded itself: it fires {loaded[0]} ticks from the pull");
    }

    /// <summary>A gun held keeps its own rate.</summary>
    IEnumerable<int> Keeps(Vessel v, BlockType t, WeaponDef def)
    {
        int was = _game.Arms.MountedFired;
        const int Held = 240;
        for (int k = 0; k < Held; k++) { Fill(v); v.Bar.Shoot(Gun, null, _game.Arms, 1f / 60f, true, k == 0); yield return 0; }
        int shots = _game.Arms.MountedFired - was;
        float due = Held / 60f / def.SecondsPerShot;
        Check(MathF.Abs(shots - due) <= 2f, $"a {t.Id} held {Held / 60} s keeps its own rate, its wait run down once a tick ({shots} rounds, {due:F0} by its {60f / def.SecondsPerShot:F0} a minute)");
    }

    /// <summary>STAGING: its bank full, and nothing hostile about, which a turret would shoot at by itself between the pulls.</summary>
    void Fill(Vessel v)
    {
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        Harness.Alone(_game.Zone);
        if (v.Turrets.TargetOf(Gun) is { } who && who is not Creature) throw new InvalidOperationException($"SET-UP MISS: {v.Structure.Name}'s turret has {who} to shoot at");
    }

    /// <summary>Left alone, its bank kept full.</summary>
    IEnumerable<int> Charged(Vessel v, int ticks)
    {
        for (int k = 0; k < ticks; k++) { Fill(v); yield return 0; }
    }

    /// <summary>Its trigger pulled and held till a shot goes (ticks from the pull into <paramref name="took"/>, -1 if none in ten seconds), then let go.</summary>
    IEnumerable<int> Pull(Vessel v, int[] took)
    {
        int was = _game.Arms.MountedFired;
        took[0] = -1;
        for (int k = 0; k < 600; k++)
        {
            Fill(v);
            v.Bar.Shoot(Gun, null, _game.Arms, 1f / 60f, true, k == 0);
            if (_game.Arms.MountedFired > was) { took[0] = k; yield break; }
            yield return 0;
        }
    }

    /// <summary>Held till its magazine is empty.</summary>
    IEnumerable<int> Empty(Vessel v, WeaponDef def)
    {
        int left = def.Magazine - 2, was = _game.Arms.MountedFired; // (two gone on the pulls before)
        for (int k = 0; k < 1200 && _game.Arms.MountedFired - was < left; k++)
        {
            Fill(v);
            v.Bar.Shoot(Gun, null, _game.Arms, 1f / 60f, true, k == 0);
            yield return 0;
        }
    }

    /// <summary>A platform with the gun on a plinth at its middle, a bank, a core and its ammo.</summary>
    Vessel Armed(BlockType t, WeaponDef def, Vector3 at)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Gun wait " + t.Id, Mode = GalHack.Structures.CoreMode.Base };
        int half = Math.Max(4, Math.Max(t.Size.X, t.Size.Z) + 1);
        for (int x = -half; x <= half; x++) for (int z = -half; z <= half; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        for (int x = 0; x < t.Size.X; x++) for (int z = 0; z < t.Size.Z; z++) s.Set(new Int3(x, 1, z), Building.Make(s, cat.Type("iron-plated")));
        s.Set(Gun, Building.Make(s, t));
        s.SetCore(new Int3(-half, 1, half), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(half, 1, half), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(half - 2, 1, half), Building.Make(s, cat.Type("container-t1")));
        CoreCraft.Bank(s, cat, Enumerable.Range(-half + 1, 5).Select(x => new Int3(x, 1, half)).Where(c => !s.Has(c)));
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(_game.Zone, s, at.ToNumerics(), 0f);
        v.Storage.Add("biofuel", 20);
        if (def.Ammo != "") v.Storage.Add(def.Ammo, 60);
        Fill(v);
        return v;
    }
}
