using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// MEASURING ONLY (--part=measure --walls=1|2): the same fight round the same walled base under each way of holding fire, then how high a gun has to stand
/// over a wall of ours before its line to the ground past it is its own. Figures for the owner's question; it checks nothing.
/// </summary>
public partial class FireConeTest
{
    static readonly (float X, float Z, string Turret)[] Posts = { (-20f, -14f, "turret-minigun"), (20f, -16f, "turret-flak"), (-18f, 18f, "turret-pd"), (14f, 22f, "turret-rocket") };

    IEnumerable<int> Measure(Vector3 site)
    {
        int tall = int.Parse(Arg("walls") ?? "1"), seed = Rolled.Next();
        if (Arg("heights") != null) foreach (int x in Heights(site)) yield return x;
        foreach (string way in (Arg("ways") ?? "main+rule+higher+share10+share25+one").Split('+')) foreach (int x in Round(site, tall, way, new Random(seed))) yield return x;
        Check(true, "measured");
    }

    /// <summary>The walls, the four guns and their stores as one structure on one core: its own blocks are the older rule's.</summary>
    Vessel One(Vector3 site, int tall)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Base", Mode = GalHack.Structures.CoreMode.Base };
        void Put(int x, int y, int z, string id) => s.Set(new Int3(x, y, z), Building.Make(s, cat.Type(id)));
        for (int x = -31; x <= 31; x++) for (int z = -31; z <= 31; z++) Put(x, 0, z, "iron-plated");
        for (int i = -31; i <= 31; i++) for (int y = 1; y <= tall; y++) { Put(i, y, -31, "iron-plated"); Put(i, y, 31, "iron-plated"); Put(-31, y, i, "iron-plated"); Put(31, y, i, "iron-plated"); }
        foreach (var (px, pz, turret) in Posts)
        {
            Int3 size = cat.Type(turret).Size;
            for (int x = 0; x < size.X; x++) for (int y = 1; y <= 2; y++) for (int z = 0; z < size.Z; z++) Put((int)px + x, y, (int)pz + z, "iron-plated");
            s.Set(new Int3((int)px, 3, (int)pz), Building.Make(s, cat.Type(turret)));
        }
        s.SetCore(new Int3(0, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        for (int i = 0; i < 4; i++) { Put(-6 + 4 * i, 1, 6, "generator-t1"); Put(-6 + 4 * i, 1, -6, "capacitor-t1"); }
        Put(5, 1, 0, "container-t1");
        Put(-5, 1, 0, "container-t1");
        s.DirtyChunks.Clear();
        float high = new[] { -31f, 0f, 31f }.SelectMany(x => new[] { -31f, 0f, 31f }.Select(z => Ground(site + new Vector3(x, 0f, z)).Y)).Max();
        Vessel v = Vessel.SpawnBase(Zone, s, (site with { Y = high + 0.5f }).ToNumerics(), 0f);
        v.Storage.Add("biofuel", 20);
        foreach (var (_, _, turret) in Posts) v.Storage.Add(Zone.Data.Mounts.OfItem(turret).Ammo, 60);
        return v;
    }

    IEnumerable<int> Round(Vector3 site, int tall, string way, Random rand)
    {
        Vector3 At(float x, float z) => Ground(site + new Vector3(x, 0f, z));
        var ours = new List<Vessel>();
        List<Vessel> decks;
        if (way == "one") { ours.Add(One(site, tall)); decks = ours.ToList(); }
        else
        {
            ours.Add(Parked("Base", Claim.Sleepers, At(0f, 0f) + Vector3.Up * 2.5f, 0f, new Int3(17, 5, 13)));
            foreach (var (x, z, size) in new[] { (0f, -30f, new Int3(61, tall, 1)), (0f, 32f, new Int3(61, tall, 1)), (-31f, 1f, new Int3(1, tall, 61)), (31f, 1f, new Int3(1, tall, 61)) })
                ours.Add(Parked("Wall", Claim.Sleepers, At(x, z) + Vector3.Up * (tall * 0.5f), 0f, size));
            decks = Posts.Select(p => Deck(At(p.X, p.Z), 0f, p.Turret)).ToList();
            ours.AddRange(decks);
        }
        var others = new HashSet<Vessel>(Zone.Vessels);
        foreach (Vessel d in decks)
        {
            d.Turrets.Higher = way == "higher";
            d.Turrets.Cone.Share = way switch { "main" => -1f, "share10" => 0.10f, "share25" => 0.25f, _ => 0f };
            if (way.StartsWith("share")) d.Turrets.Cone.Lines = 60;
        }
        Vector3 stand = way == "one" ? decks[0].ToWorld(new N.Vector3(0f, 0.8f, 10f)) : At(0f, 10f) + Vector3.Up * 0.3f;
        _game.Survivor.PlaceOutside(stand.ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        var whole = ours.ToDictionary(o => o, o => o.Structure.Blocks().ToDictionary(b => b.pos, b => b.block.Hp));
        Zone.Wildlife.Frozen = false;
        var husks = new List<Creature>();
        var hit = new HashSet<ulong>();
        int put = 0, down = 0, fired = _game.Arms.MountedFired;
        const int Seconds = 45;
        for (int t = 0; t < Seconds * 60; t++)
        {
            Keep();
            foreach (Creature h in husks) if (Now(h).Dead || Now(h).Health < 99.5f) hit.Add(h.Born);
            down += husks.RemoveAll(h => Now(h).Dead || Now(h).Removed);
            if (husks.Count < 8 && t % 20 == 0)
            {
                float round = rand.NextSingle() * MathF.Tau, away = 45f + 25f * rand.NextSingle();
                husks.Add(Husk(site + new Vector3(MathF.Cos(round), 0f, MathF.Sin(round)) * away));
                put++;
            }
            foreach (Vessel d in decks) d.Power.ChargeMJ = d.Power.CapacityMJ;
            yield return 0;
        }
        Zone.Wildlife.Frozen = true;
        fired = _game.Arms.MountedFired - fired;
        int ready = decks.Sum(d => d.Turrets.Ready), held = decks.Sum(d => d.Turrets.HeldBefore + d.Turrets.HeldBehind + d.Turrets.HeldUnknown);
        int hurt = 0, gone = 0;
        var which = new List<string>(); // (a wall's blocks by their row from its top, whatever else by name)
        string Which(Vessel o, Int3 pos) { int top = whole[o].Keys.Max(p => p.Y); return o.Name == "Wall" ? $"a wall's row {top - pos.Y + 1} from the top" : $"{o.Name}'s own"; }
        foreach (Vessel o in ours)
            foreach (var (pos, hp) in whole[o])
                if (!o.Structure.TryGet(pos, out Block now)) { gone++; which.Add($"{Which(o, pos)}, gone or cut off"); }
                else if (now.Hp < hp - 0.01f) { hurt++; which.Add($"{Which(o, pos)}, {(now.Broken ? "broken" : "hurt")}"); if (now.Broken) gone++; }
        // A wall one block high comes in two at one broken block, and what is cut off its core is a structure of its own: whole blocks, no longer the wall's.
        var cut = Zone.Vessels.Where(v => !others.Contains(v) && !ours.Contains(v)).ToList();
        int off = cut.Sum(v => v.Structure.Blocks().Count());
        GD.Print($"  (MEASURED walls {tall} m, {way}: held {100.0 * held / Math.Max(1, ready):F0}% of {ready} ready ticks; {fired} rounds in {Seconds} s; {put} Husks, {hit.Count} hit, {down} down; ours: {hurt} blocks hurt, {gone - off} broken, {off} cut off with them: {string.Join("; ", which.GroupBy(w => w).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"))})");
        foreach (Creature h in husks) if (!Now(h).Dead) Zone.Wildlife.SimOf(Now(h), out _).Kill(Now(h), null);
        foreach (Vessel o in ours.Concat(cut)) Zone.Remove(o);
        Keep();
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>A gun 16 m behind a wall of ours, its pivot this far over the wall's top: the share of marks on level ground 25 to 70 m off that the rule as it is leaves it.</summary>
    IEnumerable<int> Heights(Vector3 site)
    {
        foreach (int tall in new[] { 1, 2 })
        {
            Vessel wall = Parked("Wall", Claim.Sleepers, site + new Vector3(0f, 60f + tall * 0.5f, -16f), 0f, new Int3(41, tall, 1)), gun = Deck(site, 0f, "turret-minigun"); // (60 m up: nothing but the wall is by the line)
            foreach (int x in _drive.Wait(20)) yield return x;
            foreach (string turret in Posts.Select(p => p.Turret))
            {
                WeaponDef def = Zone.Data.Mounts.OfItem(turret);
                var row = new List<string>();
                for (float over = 0.5f; over <= 16f; over += over < 6f ? 0.5f : 1f)
                {
                    int free = 0, of = 0;
                    Vector3 from = site + Vector3.Up * (60f + tall + over);
                    for (float far = 25f; far <= 70f; far += 2.5f)
                    {
                        Vector3 mark = site + new Vector3(0f, 61f, -far);
                        gun.Turrets.Cone.Lines = 100000;
                        gun.Turrets.Cone.Begin(0.6f);
                        of++;
                        if (gun.Turrets.Cone.Shut(TurretTest.Gun, def, from, mark - from, _game.Arms, out _) == false) free++;
                    }
                    row.Add($"{over:0.#}:{100 * free / of}");
                    if (free == of) break;
                }
                GD.Print($"  (HEIGHT over a {tall} m wall 16 m off, {turret}, spread {def.Spread:0.#}°: {string.Join(" ", row)})");
            }
            Zone.Remove(wall);
            Zone.Remove(gun);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
    }
}
