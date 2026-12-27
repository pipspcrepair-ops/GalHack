using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Claims (T2.3 slice 2): a structure's claim is its core's, and a spill keeps the claim of what it spilled from. On the run's world
/// (any kind: nothing here needs air or life), on flat ground: a core the sleeper sets down founds a base that is theirs (the visor
/// marks it); a base of ours whose core is shot out is nobody's (its other blocks stand on, no longer marked); a stranger's hold
/// broken open spills its cargo into a bag that is theirs, not one called yours; and our own hold's spills into your bag. The holds
/// and the row of ours are set down directly; the core is set down as a player does, from the toolbar.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/ClaimsTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class ClaimsTest : FocusScene
{
    protected override double WatchdogMinutes => 10;

    Game.Game G => Play.Game;
    Vector3 _site;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Quiet(G);
        _site = Play.FlatSpot(G.Start, 70f, (float)Rolled.NextDouble() * Mathf.Tau, span: 30f);
        foreach (int x in Founded()) yield return x;
        foreach (int x in CoreShotOut()) yield return x;
        Lootable theirs = null, ours = null;
        foreach (int x in Spilled(Claim.Of(Faction.Reavers), new Vector3(-12f, 0f, 8f), b => theirs = b)) yield return x;
        Check(theirs != null && theirs.Name == "Bag" && theirs.Claim == Claim.Of(Faction.Reavers), $"a stranger's hold broken open spills its cargo into a bag that is theirs, not one called yours ({Said(theirs)})");
        foreach (int x in Spilled(Claim.Sleepers, new Vector3(12f, 0f, 8f), b => ours = b)) yield return x;
        Check(ours != null && ours.Name == "Your bag" && ours.Claim.Ours, $"our own hold broken open spills its cargo into your bag ({Said(ours)})");
    }

    static string Said(Lootable bag) => bag == null ? "no bag beside it" : $"'{bag.Name}', claim {bag.Claim}, {bag.Storage.Count("stone")} stone";

    /// <summary>Marked on the visor as one of the sleeper's own structures.</summary>
    bool Marked(Vessel v) => G.Visor.Markers().Any(m => m.Kind is "base" or "vessel" && m.Tag == v.Name.ToUpperInvariant());

    /// <summary>A core given (set-up, printed) and set down from the toolbar on flat ground: the base it founds is the sleeper's.</summary>
    IEnumerable<int> Founded()
    {
        foreach (int x in StandAt(G, _site + new Vector3(5f, 0f, 0f))) yield return x;
        G.Pack.Add("core", 1);
        GD.Print("  (set-up: a core given)");
        foreach (int x in Play.ToToolbar("core", 3)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Vessel founded = null;
        System.Action<Vessel> started = v => founded = v;
        G.Builder.Started += started;
        foreach (int x in Play.PlaceOnGround(3, _site)) yield return x;
        G.Builder.Started -= started;
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        Check(founded != null && Marked(founded),
            $"a core set down founds a base the visor marks as yours ({(founded == null ? $"none founded: '{G.Builder.Verdict}'" : $"{founded.Name}, claim {founded.Structure.Claim}")})");
    }

    /// <summary>A row of ours (set down directly, a core and four blocks), its core shot out: what stands is nobody's.</summary>
    IEnumerable<int> CoreShotOut()
    {
        foreach (int x in StandAt(G, _site + new Vector3(-6f, 0f, -14f))) yield return x;
        Vessel v = TestRows.Row(G, Claim.Sleepers, true, (float)Rolled.NextDouble() * Mathf.Tau, out _, off: 6f);
        v.Structure.Name = "Claimed row";
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        bool before = Marked(v);
        Int3 core = v.Structure.Core.Value;
        v.Hits.Shot(core, v.ToWorld(StructureBridge.CellCenter(v.Structure, core)).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        Check(before && v.Structure.Core == null && v.Structure.Count > 0 && G.Zone.Vessels.Contains(v) && !Marked(v),
            $"a base of ours with its core shot out is nobody's: its {v.Structure.Count} other blocks stand, no longer marked as yours (marked before {before}, claim {v.Structure.Claim})");
    }

    /// <summary>
    /// A hold claimed by <paramref name="claim"/> (set down directly: a core, a container and a steel block), filled to the brim and its
    /// container shot out: the bag the cargo that no longer fits spilled into, beside it (none if no container broke).
    /// </summary>
    IEnumerable<int> Spilled(Claim claim, Vector3 offset, System.Action<Lootable> spilled)
    {
        foreach (int x in StandAt(G, _site + offset + new Vector3(0f, 0f, -8f))) yield return x;
        Catalogue cat = G.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = claim.Ours ? "Our hold" : "Their hold", Mode = CoreMode.Base };
        Building.Place(s, Int3.Zero, Building.Make(s, cat.CoreType), claim);
        Int3 box = new(1, 0, 0);
        Building.Place(s, box, Building.Make(s, cat.Type("container-t1")), Claim.None);
        Building.Place(s, new Int3(-1, 0, 0), Building.Make(s, cat.Type("steel")), Claim.None);
        s.DirtyChunks.Clear();
        Vector3 at = G.Zone.Grounds.NaturalAt(_site.X + offset.X, _site.Z + offset.Z);
        Vessel v = Vessel.SpawnBase(G.Zone, s, (at + Vector3.Up * (s.Grid.CellSize * 0.5f + 0.3f)).ToNumerics(), 0f);
        foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        int stored = v.Storage.Add("stone", 1_000_000);
        GD.Print($"  (set-up: {v.Name}, claimed by {claim}, set down with {stored} stone in its hold)");
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        v.Hits.Shot(box, v.ToWorld(StructureBridge.CellCenter(s, box)).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        Vector3 hold = v.Body.InParentPosition.ToGodot();
        GD.Print($"  ({v.Name}: its container {(s.Has(box) ? "still stands" : "shot out")}, {v.Storage.Count("stone")} stone left in its hold)");
        spilled(s.Has(box) ? null : G.Zone.Loot.All.Where(l => l.Kind == LootKind.Bag && l.Storage.Count("stone") > 0 && l.Position.DistanceTo(hold) < 6f).OrderBy(l => l.Position.DistanceTo(hold)).FirstOrDefault());
    }
}
