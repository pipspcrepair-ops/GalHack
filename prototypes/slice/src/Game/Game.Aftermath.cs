using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using Godot;
using Slice.Items;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using Wildlife;

namespace Slice.Game;

/// <summary>
/// After a sleeper dies (owner, 16 Nov), and the goods people give up. Whoever was fighting stops:
/// every creature of every sim drops the sleeper (<see cref="Brain.TargetDied"/>) and every town stands
/// its fighters down while the body lies there. Each death leaves its own corpse where they fell, held by
/// the world they died in and kept by its wildlife as any body is, labelled with the sleeper: carrion
/// eaters find it, and people near may go through the motions of rummaging through the bag beside it
/// (taking nothing). A Husk that made the kill kneels on it and puts its worms into the face
/// (<see cref="Brain.Infest"/>), and the body rises a Husk in the sleeper's suit, and keeps about the
/// bag: the bag holds what rose from its owner, so it is met there however far off you went. And the
/// bundle a frightened one tosses down at gunpoint comes down as a bag in front of you.
/// </summary>
public partial class Game
{
    /// <summary>Bags tossed down at gunpoint (tests).</summary>
    public int Offered { get; private set; }

    /// <summary>What each one gave up at gunpoint: their bag on death holds only the rest.</summary>
    readonly Dictionary<ulong, Bill> _given = new(); // by Creature.Born: one carried across a patch move is the same one
    int _risenTick;

    /// <summary>
    /// A sleeper just died at <paramref name="feet"/>, going down toward <paramref name="fall"/>, in whatever world holds their body
    /// (never the view's): their corpse is left lying there, labelled with them, in the sim of whatever killed them, else the world's
    /// open country, and everyone stands down. Returns the corpse.
    /// </summary>
    Creature Aftermath(Sleeper dead, Vector3 feet, Vector3 fall)
    {
        WildlifePatch patch = dead.Body.Zone.Wildlife;
        Creature killer = dead.HurtBy is { Removed: false } by && Engine.GetPhysicsFrames() - dead.HurtAt < 180 ? by : null;
        dead.HurtBy = null;
        LifePatch here = patch.PatchAt(feet);
        Vector3 origin = here.Origin;
        WildSim sim = killer != null ? patch.SimOf(killer, out origin) : here.Sim;
        Species s = Slice.Player.CharacterModel.Corpse(dead.Suit.Sim.Player.Gear.HelmetOn);
        Creature body = killer?.Space != null ? sim.SpawnIn(s, killer.Space, feet - origin) : sim.Spawn(s, feet - origin);
        body.BodyOf = dead;
        body.Yaw = dead.Body.Heading;
        body.HitDir = fall;
        sim.Kill(body, killer?.AsTarget); // (a Husk's kill: it kneels on it, Brain.Infest)
        // Nobody goes on fighting a body.
        Vector3 things = BagOf(dead, dead.Body.Zone, feet)?.WorldPosition ?? feet; // (what there is to go through)
        foreach (LifePatch p in patch.Patches) Brain.TargetDied(p.Sim, dead.Target, p.PatchLocal(things));
        foreach (DeepSite site in patch.Sites) Brain.TargetDied(site.Sim, site.FrameOf(dead.Target), site.Local(things));
        foreach (Town t in dead.Body.Zone.Places.Met) t.StandDown();
        return body;
    }

    /// <summary>A sleeper's bag (labelled with them) lying nearest a point in a world, or null.</summary>
    static Lootable BagOf(Sleeper s, SurfaceZone world, Vector3 near) =>
        world.Loot.All.Where(l => l.Kind == LootKind.Bag && l.Owner == s).OrderBy(l => l.WorldPosition.DistanceSquaredTo(near)).FirstOrDefault();

    /// <summary>
    /// One held at gunpoint in a world tossed down a bundle of their goods to make you leave: a share of what they carry
    /// by how frightened they are, never all of it, thrown from their hands to land on the ground between you.
    /// </summary>
    void OnOffered(SurfaceZone world, Creature c, Vector3 at, float fear)
    {
        WildlifePatch patch = world.Wildlife;
        if (c.Species.Figure is not { } f) return;
        Bill goods = BodyDrops(world, c.Species, c.Born);
        int total = goods.Sum(kv => kv.Value);
        if (total == 0) return;
        int give = Math.Clamp((int)MathF.Ceiling(total * (0.25f + 0.5f * fear)), 1, Math.Max(1, total - 1));
        var bundle = new Bill();
        foreach (var (id, n) in goods)
        {
            int k = Math.Min(n, give);
            if (k <= 0) break;
            bundle.Add(id, k);
            give -= k;
        }
        if (!_given.TryGetValue(c.Born, out Bill had)) _given[c.Born] = had = new Bill();
        foreach (var (id, n) in bundle) had.Add(id, n);
        Vector3 hands = patch.WorldOf(c) + Vector3.Up * f.Height * 0.72f + c.Forward * 0.3f;
        patch.SimOf(c, out Vector3 frame);
        world.Loot.Toss(bundle, hands, at + frame, "Bag", Lootables.BagColour(f), Claim.None, c); // given up: no one's
        Offered++;
    }

    /// <summary>A sleeper's corpse rose a Husk in a world: their bag there keeps it, to be met about it.</summary>
    void OnTurned(SurfaceZone world, SeizeEvent e)
    {
        if (e.Turned == null || e.Victim is not CreatureTarget { Creature: { BodyOf: Sleeper s } was }) return;
        if (BagOf(s, world, world.Wildlife.WorldOf(was)) is not { } bag) return;
        bag.Risen = e.Turned.Species;
        bag.RisenNow = e.Turned;
    }

    /// <summary>
    /// What rose from a bag's owner keeps about it, in every world running (T2.7: drawn or not): once a second, a bag whose Husk the
    /// open country's sim has lost (its patch moved off and back) has it rise again near it, wandering there. One killed is gone for
    /// good (<see cref="Laid"/>).
    /// </summary>
    void KeepRisen()
    {
        if (++_risenTick % 60 != 0) return;
        foreach (SurfaceZone world in Worlds.AllZones())
            if (Runs(world)) KeepRisenIn(world);
    }

    void KeepRisenIn(SurfaceZone world)
    {
        WildlifePatch patch = world.Wildlife;
        if (patch == null) return;
        foreach (Lootable l in world.Loot.All)
        {
            if (l.Risen == null || patch.Holder(l.WorldPosition) is not { } held) continue;
            Wildlife.WildSim sim = held.Sim;
            if (sim.Creatures.FirstOrDefault(c => c.Species == l.Risen && !c.Removed && !c.Dead) is { } now)
            {
                l.RisenNow = now; // (carried across a new patch: the same one)
                continue;
            }
            Vector3 bag = held.PatchLocal(world.NearestCopy(l.WorldPosition, held.Origin));
            if (!sim.Terrain.Inside(bag, 30f)) continue;
            var rng = new Rng(l.Risen.Seed ^ (ulong)_risenTick);
            float a = rng.Range(0f, MathF.Tau), r = rng.Range(4f, 14f);
            Creature h = sim.Spawn(l.Risen, sim.FreeSpot(bag + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r, rng));
            h.Home = bag;
            l.RisenNow = h;
        }
    }

    /// <summary>A Husk that rose from a bag's owner was killed: nothing rises there again.</summary>
    void Laid(Species s)
    {
        foreach (SurfaceZone world in Worlds.AllZones())
            foreach (Lootable l in world.Loot.All)
                if (l.Risen == s) { l.Risen = null; l.RisenNow = null; }
    }
}
