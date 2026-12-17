using Slice.Places;
using Slice.Player;
using Wildlife;

namespace Slice.Surface;

/// <summary>Who someone is by ID in this world: the one lookup from a shooter's ID (a shot's, a hit's) to the one who fired.</summary>
public partial class SurfaceZone
{
    /// <summary>The ID of one who can fire or be credited: a sleeper, a creature or a town's person (0 for anything else: the world).</summary>
    public static ulong IdOf(object who) => who switch
    {
        Sleeper s => s.Id,
        Creature c => c.Born,
        Town.Person p => p.Id,
        _ => 0,
    };

    /// <summary>
    /// The sleeper, creature or town's person with this ID in this world, or null: not here (0, gone from the world, taken away,
    /// or never in it). A shooter in another world is not here; resolving one there is root-fix task T3.1b's.
    /// </summary>
    public object Whose(ulong id)
    {
        if (id == 0) return null;
        for (int i = 0; i < Game.Sleepers.Count; i++) // by index: no enumerator boxed per shot
        {
            Sleeper s = Game.Sleepers[i];
            if (s.Id == id) return s.Body.Zone == this ? s : null;
        }
        foreach (Town t in Places.Towns)
            foreach (Town.Person p in t.People)
                if (p.Id == id) return p.Gone ? null : p;
        WildlifePatch w = Wildlife;
        for (int si = 0; si < w.SimCount; si++)
        {
            var list = w.SimAt(si, out _).Creatures;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Born == id && !list[i].Removed) return list[i];
        }
        return null;
    }
}
