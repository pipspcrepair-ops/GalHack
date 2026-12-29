using System;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Places;
using Slice.Surface;
using Wildlife;

namespace Slice.Player;

/// <summary>
/// Taking a dead body (the Sleeper tool's blast, a vessel's harvester): what it had goes into a store, what can't fit stays on
/// it, so in a bag where the body lay (owner), and the body is gone. A sleeper's own body is the aftermath's, never taken.
/// </summary>
public static class Carcass
{
    /// <summary>How far into the ground a dead body may lie: its pose lies flat, so on a slope part of it sinks below the surface, m.</summary>
    public const float Sunk = 0.5f;

    /// <summary>The first dead body along a line (a creature's or a person's, anyone's but a sleeper's), on past the living; null when none.</summary>
    public static object Along(SurfaceZone zone, Vector3 from, Vector3 dir, float reach) => Along(zone, from, dir, reach, out _);

    /// <summary>The same, and how far along the line it is met.</summary>
    public static object Along(SurfaceZone zone, Vector3 from, Vector3 dir, float reach, out float met)
    {
        float at = met = 0f;
        for (int k = 0; k < 4 && at < reach; k++)
        {
            if (!zone.Look(from + dir * at, dir, reach - at, Mask.Dead, out LookHit b)) return null;
            met = at + b.Distance;
            if (b.Thing is Creature { Dead: true } c && c.Species.Id != CharacterModel.Sleeper.Id || b.Thing is Town.Person { Dead: true }) return b.Thing;
            at += b.Distance + 0.5f;
        }
        return null;
    }

    /// <summary>Where a body lies: a creature's, the middle of its posed body (a body lying stretched out reaches a metre or more from its root).</summary>
    public static Vector3 At(SurfaceZone zone, object body) => body is Town.Person p ? p.Town.World(p.Pos)
        : body is Creature c ? zone.Wildlife.WorldOf(c) + c.Rig.BoundsCenter - c.Position : Vector3.Zero;

    /// <summary>
    /// Takes a dead body: its things into <paramref name="put"/> (given each item, its count and its age, the share of its shelf life
    /// spent since it died; it says how many it took), and the body is gone.
    /// </summary>
    public static void Take(SurfaceZone zone, object body, Func<string, int, double, int> put)
    {
        if (zone.Loot.All.FirstOrDefault(l => l.Kind == LootKind.Corpse && l.Owner == body) is Lootable loot)
        {
            Bill held = loot.Storage.Contents;
            foreach (var (id, n) in held.ToList())
                if (put(id, n, held.SpentOf(id)) is int taken and > 0) loot.Storage.Remove(id, taken);
            loot.Grid.Reconcile();
        }
        if (body is Town.Person person) person.Town.Unbody(person);
        else ((Creature)body).Removed = true;
    }
}
