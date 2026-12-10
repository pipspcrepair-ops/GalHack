using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GalHack.Claims;
using GalHack.Items;
using Godot;
using PlanetSurface.Infra;
using PoiGenerator.Gen;
using Slice.Items;
using Slice.Surface;

namespace Slice.Places;

/// <summary>
/// The small ruins' caches, for the game: a ruin isn't a place that stands up, it is drawn by the
/// planet's infrastructure layer, so this opens what it rolled. When you come near one, its century is
/// spawned on a worker from the ruin's own seed (the same blocks the drawing has) and each cache
/// becomes a container in the zone, once, kept for the game. The drawn crate is its look.
/// </summary>
public partial class RuinLoot : Node
{
    public SurfaceZone Zone;
    /// <summary>Its world's places: the points they stand round.</summary>
    PoiPlaces Places => Zone.Places;

    public override void _Ready()
    {
        if (Zone == null) throw new InvalidOperationException($"{Name} was made without its world");
    }

    readonly HashSet<FlavourRuin> _done = new();
    Task<(FlavourRuin Ruin, PoiInstance Inst)> _spawn;
    double _scan;

    /// <summary>Containers made so far (tests).</summary>
    public int Made { get; private set; }

    public override void _Process(double delta)
    {
        if (!Zone.PlacesIn) return;
        if (_spawn != null)
        {
            if (!_spawn.IsCompleted) return;
            Task<(FlavourRuin Ruin, PoiInstance Inst)> done = _spawn;
            _spawn = null;
            if (done.IsFaulted) Zone.Fault("opening a ruin's caches", done.Exception); // (the ruin keeps its drawn crates, unopened)
            else Make(done.Result.Ruin, done.Result.Inst);
            return;
        }
        if ((_scan -= delta) > 0) return;
        _scan = 1;
        // A ruin's caches are opened up as a point comes within the spawn distance of it.
        float reach = Zone.Settings.SpawnDistance;
        foreach (FlavourRuin ruin in Zone.Planet.Infra.Ruins)
        {
            if (_done.Contains(ruin)) continue;
            var (cx, cz) = ruin.Center;
            var middle = new Vector3((float)cx, 0f, (float)cz);
            Vector3 point = Places.NearestPoint(middle);
            if (new Vector2(point.X - middle.X, point.Z - middle.Z).Length() > reach) continue;
            _done.Add(ruin);
            WorldProfile profile = Zone.Planet.Profile;
            _spawn = Zone.Generation.Run(_ => (ruin, ruin.Spawn(profile)));
            return;
        }
    }

    void Make(FlavourRuin ruin, PoiInstance inst)
    {
        ItemCatalogue items = Zone.Data.Items;
        int[] size = Zone.Data.Rules.Containers.Corpse;
        var (cx, cz) = ruin.Center;
        Vector3 point = Places.NearestPoint(new Vector3((float)cx, 0f, (float)cz));
        foreach (LootCache c in inst.Caches)
        {
            var bill = new Bill();
            int k = 0;
            foreach (LootItem li in c.Items)
                if (items.TryGet(li.Id, out ItemDef def)) bill.Add(def.Id, PoiPlaces.CountOf(def, c.Tier, Hash.Cell(c.Cell, (uint)(++k * 31))));
            Slice.Arms.ArmsLoot.Add(bill, inst.Family.Tags, c.Tier, c.Secret, (int)inst.Tech, Hash.Cell(c.Cell, 0xA77u), Zone.Data.Arms, items); // weapons by place and rarity
            Vector3 at = Zone.Planet.NearestCopy(new Vector3(ruin.OriginX + c.Cell.X + 0.5f, ruin.OriginY + c.Cell.Y + 0.05f, ruin.OriginZ + c.Cell.Z + 0.5f), point);
            Lootable loot = Zone.Loot.Create(LootKind.Cache, "Cache", at, Math.Max(4, size[0]), Math.Max(3, size[1]), Claim.None, bill);
            loot.Radius = 0.55f;
            loot.Node.Visible = false; // the drawn ruin has the crate
            Made++;
        }
    }
}
