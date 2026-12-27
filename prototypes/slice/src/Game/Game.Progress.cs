using System;
using System.Collections.Generic;
using GalHack.Physics.Engine;
using Godot;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using Wildlife;
using Layers = GalHack.Physics.Layers;

namespace Slice.Game;

public partial class Game
{
    int _progressTick;

    /// <summary>
    /// Experience from playing: digging ore, cutting plants, building (crafting and kills are counted where they happen), with the
    /// local sleeper's tools; and the view of the local sleeper's own progress: each earning on the visor's XP line, a new level,
    /// an unlock and a recipe learnt as news in the notices' slot.
    /// </summary>
    void WireProgress()
    {
        ProgressRules.XpRules xp = Zone.Data.Progress.Xp;
        Progress mine = Local.Progress;
        Tool.OreDug += cells => mine.Earn(cells * xp.OreCell, "ore");
        Tool.PlantCut += () => mine.Earn(xp.Plant, "plant cut");
        Builder.BlockPlaced += (v, earned) => { Stats.Placed++; mine.Earn(earned, "building"); };
        mine.Earned += Visor.Xp;
        mine.LevelledUp += (level, points) => Visor.LevelUp(level, points);
        mine.Unlocked += n => Notices.Post(NoticeKind.Unlock, "UNLOCKED", n.Name);
        mine.Learnt += n => Notices.Post(NoticeKind.Learnt, "LEARNT", n.Name);
        Builder.Claimed += v =>
        {
            Local.Progress.Earn(40, "wreck claimed");
            Notices.Post(NoticeKind.Claimed, "CLAIMED", v.Name);
        };
    }

    /// <summary>Exploring experience, a few times a second, each sleeper their own where they are: deposits they come near, species they meet.</summary>
    void TrackProgress()
    {
        if (++_progressTick % 15 != 0) return;
        foreach (Sleeper s in _sleepers) Explore(s);
    }

    void Explore(Sleeper s)
    {
        SurfaceZone world = s.Body.Zone;
        ProgressRules.XpRules xp = world.Data.Progress.Xp;
        Vector3 feet = s.Body.WorldFeet;
        foreach (var (kind, at) in s.Deposits.Near(world, feet))
        {
            if (new Vector2(at.X - feet.X, at.Z - feet.Z).Length() > xp.DepositRadius) continue;
            if (s.Progress.Discover(Discoveries.Deposit(Worlds.WorldKeyOf(world), world, at), xp.Deposit, $"{kind} deposit found")) Stats.DepositsFound++;
        }
        LifePatch near = world.Wildlife.PatchAt(feet);
        if (near != null)
        {
            Vector3 local = near.PatchLocal(world.NearestCopy(feet, near.Origin));
            foreach (Creature c in near.Sim.Creatures)
            {
                if (c.Removed || c.Dead || (c.Position - local).Length() > 25f) continue;
                if (s.Progress.Discover($"species:{c.Species.Id}", xp.Species, $"met a {c.Species.CommonName}")) Stats.SpeciesMet++;
            }
        }
        // And what lives in places and caves, met where it lives.
        foreach (DeepSite site in world.Wildlife.Sites)
        {
            Vector3 there = site.Local(feet);
            foreach (Creature c in site.Sim.Creatures)
            {
                if (c.Removed || c.Dead || (c.Position - there).Length() > 15f) continue;
                if (s.Progress.Discover($"species:{c.Species.Id}", xp.Species, $"met a {c.Species.CommonName}")) Stats.SpeciesMet++;
            }
        }
    }
}

/// <summary>
/// What a discovery is keyed by (offworld audit items 21 to 24), each by the world or system it is in, so the same on another world is
/// another discovery: a deposit (its ID, from its cell under its world's key), an orbit reached and a world landed on (their world's
/// key), a star folded to (its system's root). A species is met by its ID, which carries its world (each world's bestiary prefixes
/// its species with its own seed). A deposit's key is its chart key too.
/// </summary>
public static class Discoveries
{
    public static string Deposit(WorldKey world, SurfaceZone zone, Vector3 at) => Seeds.Record(Slice.Worlds.WorldManager.DepositId(world, zone, at));
    public static string Orbit(WorldKey world) => "orbit " + world.Record;
    public static string Landing(WorldKey world) => "landed " + world.Record;
    public static string Fold(ulong system) => "fold " + Seeds.Record(system);
}

/// <summary>The game's own numbers for the Stats tab: what you have done since the crash.</summary>
public sealed class GameStats
{
    public double Seconds;
    public float Walked, Flown, TopSpeed;
    public int Placed, Crafted, Kills, Deaths, Used, DepositsFound, SpeciesMet;
    Vector3? _last;

    public void Tick(Game game, float dt)
    {
        Seconds += dt;
        Vector3 at = game.Local.Body.WorldFeet;
        if (_last is Vector3 last)
        {
            float d = new Vector2(at.X - last.X, at.Z - last.Z).Length();
            if (d < 50f)
            {
                if (game.Local.Body.Seated != null) Flown += d;
                else Walked += d;
            }
        }
        _last = at;
        if (game.Local.Body.Seated is Vessel v) TopSpeed = MathF.Max(TopSpeed, v.Body.InParentVelocity.Length());
    }
}
