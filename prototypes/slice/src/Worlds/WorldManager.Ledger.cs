using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Items;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Survivor = Slice.Player.Survivor;

namespace Slice.Worlds;

/// <summary>
/// Where everything is, on disk (saves' persistence core, ARCHITECTURE.md 4c): every holder's record, committed before each
/// crossing, and what was left in a system out among the stars put back when it is come back to.
/// </summary>
public partial class WorldManager
{
    /// <summary>Where everything is, on disk (saves' persistence core), committed before each crossing; made with the start world's orbit.</summary>
    public ZoneLedger Ledger { get; private set; }

    readonly Dictionary<object, string> _ids = new(ReferenceEqualityComparer.Instance);
    int _nextId;

    /// <summary>Everything that holds items or blocks, in every zone, with where it is (the ledger's view).</summary>
    public IEnumerable<Holder> Holders()
    {
        Game.Game g = Game;
        Survivor s = g.Local.Body;
        Vessel aboard = s.Seated ?? (s.Body.Frame != null ? s.Aboard : null);
        string sleeperZone = aboard != null ? ZoneLedger.Cabin(IdOf(aboard)) : NameOf(s.Zone);
        yield return new Holder(ZoneLedger.Sleeper, "sleeper", sleeperZone, aboard != null ? IdOf(aboard) : null, "Sleeper", g.Local.Pack.Storage.Contents, 0, GalHack.Claims.Claim.Sleepers);
        foreach (SurfaceZone zone in AllZones())
        {
            if (zone == null || !zone.IsNodeReady()) continue; // not set up yet: nothing in it
            string name = NameOf(zone);
            bool freed = SystemOf(zone) != Home; // freed when its system is left: where each thing is goes in its record, to be put back
            foreach (Vessel v in zone.Vessels)
            {
                Bill items = v.Storage.Contents;
                foreach (var c in v.Machines.Values) Add(items, c.Tray);
                yield return new Holder(IdOf(v), "structure", name, null, v.Name, items, v.Structure.Count, v.Structure.Claim, freed ? PlacingOf(v, zone) : null);
            }
            foreach (Lootable l in zone.Loot.All)
                yield return new Holder(IdOf(l), "container", name, null, l.Name, l.Storage.Contents, 0, l.Claim, freed ? PlacingOf(l, zone) : null);
            foreach (Device d in zone.Devices)
            {
                Bill items = d.Storage?.Contents ?? new Bill();
                if (d.Constructor != null) Add(items, d.Constructor.Tray);
                yield return new Holder(IdOf(d), "device", name, null, d.Label, items, 0, d.Claim);
            }
        }
    }

    static void Add(Bill to, Bill from)
    {
        foreach (var (id, n) in from) to.Add(id, n);
    }

    /// <summary>A record id that stays with a thing for the game.</summary>
    public string IdOf(object thing)
    {
        if (_ids.TryGetValue(thing, out string id)) return id;
        id = thing switch
        {
            Vessel v when v == Game.Bunker?.Ruin => "bunker",
            Vessel { Derelict: not null } v => ("wreck-" + WreckPrefix(v) + v.Derelict.Id) is var w ? w[..Math.Min(64, w.Length)] : null,
            Vessel => $"structure-{++_nextId}",
            Lootable => $"container-{++_nextId}",
            Device => $"device-{++_nextId}",
            _ => $"thing-{++_nextId}",
        };
        _ids[thing] = id;
        return id;
    }

    /// <summary>The thing in play under a record id, or null.</summary>
    public object Find(string id)
    {
        foreach (var (thing, known) in _ids)
            if (known == id) return thing;
        return null;
    }

    // ---- What was left out among the stars --------------------------------------------------------

    /// <summary>Whether a ledger zone is one of a system out among the stars.</summary>
    public static bool IsStarZone(string zone) => zone != null && zone.StartsWith(ZoneLedger.Star, StringComparison.Ordinal);

    /// <summary>The ledger's zone name prefix for a system out among the stars.</summary>
    static string AbroadPrefix(int star) => ZoneLedger.StarZoneOf(star) + "/";

    /// <summary>The ledger keeps the records of every system out among the stars but those in play.</summary>
    bool KeptInLedger(string zone) => IsStarZone(zone) && !_systems.Exists(s => s.Arrived && zone.StartsWith(AbroadPrefix(s.Star), StringComparison.Ordinal));

    /// <summary>The totals of what is held: in play now, and kept in the ledger for systems out of play.</summary>
    internal (int Items, int Blocks) TotalsKept()
    {
        var (items, blocks) = ZoneLedger.Totals(Holders());
        var (keptItems, keptBlocks) = Ledger.KeptTotals();
        return (items + keptItems, blocks + keptBlocks);
    }

    /// <summary>
    /// What the ledger kept of a system's zones put back where it was, in each zone made so far: each structure from its
    /// blueprint at its place and turn with what it held and its rooms' air, each container with its contents, each under its record's id.
    /// </summary>
    internal void Restore(SystemInPlay a)
    {
        if (a == null) return;
        foreach (SurfaceZone zone in a.Zones.ToList())
        foreach (var (id, type, claim, kept, items) in Ledger.KeptIn(NameOf(zone)).ToList())
        {
            if (_ids.ContainsValue(id)) continue; // there already
            // Its place and turn were kept in its zone's frame body's own (an orbit's world moves when it is entered again).
            N.Vector3 kat = new(kept.At[0], kept.At[1], kept.At[2]);
            Vector3 at = (zone is OrbitZone o ? o.Home.ToWorld(kat) : kat).ToGodot();
            if (type == "structure" && kept.Blueprint != null)
            {
                Structure s = Blueprint.Load(kept.Blueprint, zone.Data.Catalogue, out List<string> errors); // its core brings its claim back
                if (s == null || errors.Count > 0) { GD.PrintErr($"fold: {id} didn't come back: {string.Join("; ", errors)}"); continue; }
                Vessel w = Vessel.Spawn(zone, s, at.ToNumerics(), 0f, landed: false);
                var kturn = new N.Quaternion(kept.Turn[0], kept.Turn[1], kept.Turn[2], kept.Turn[3]);
                w.Body.Rotation = zone is OrbitZone ot ? N.Quaternion.Normalize(ot.Home.Turn * kturn) : kturn;
                w.Binding.Teleport();
                w.Storage.AddAll(items);
                w.Restore(kept.Air, Game.Clock);
                _ids[w] = id;
            }
            // A container comes back with its claim; its label (an object reference) is lost until T3.1a gives things IDs.
            else if (type == "container" && zone.Loot.Spill(items, at, claim, null) is { } l) _ids[l] = id;
        }
    }

    /// <summary>
    /// Where a holder in a system out among the stars is, to be put back there: a structure's blueprint and turn, a
    /// container's place; in an orbit, in its own body's frame (the zone's fixed frame). A
    /// wreck of the orbit's own comes back from its plan, under the same id: none (its blueprint, saved at every commit
    /// out there, was 140 ms a fold).
    /// </summary>
    static ZoneLedger.Placing PlacingOf(object thing, SurfaceZone zone)
    {
        OrbitZone o = zone as OrbitZone;
        N.Vector3 Here(N.Vector3 p) => o != null ? o.Home.ToGlobe(p) : p;
        N.Quaternion Turned(N.Quaternion q) => o != null ? N.Quaternion.Normalize(N.Quaternion.Conjugate(o.Home.Turn) * q) : q;
        return thing switch
        {
            Vessel { Derelict: not null } => null,
            Vessel v when Turned(v.Body.Rotation) is var t => new ZoneLedger.Placing(Blueprint.Save(v.Structure), Floats(Here(v.Body.Position)), new[] { t.X, t.Y, t.Z, t.W }, v.AirRecords()),
            Lootable l => new ZoneLedger.Placing(null, Floats(Here(l.Position.ToNumerics())), null),
            _ => null,
        };
    }

    static float[] Floats(N.Vector3 p) => new[] { p.X, p.Y, p.Z };
}
