using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GalHack.Items;
using GalHack.Structures;
using PlanetSurface.Skies;
using Planets.Gen;
using PoiGenerator.Gen;
using Slice.Worlds;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using Int3 = GalHack.Structures.Int3;

namespace Slice.Orbit;

/// <summary>One wreck (or one piece of a wreck) to be set adrift in orbit: its blocks, where it floats, and what its hold carries.</summary>
public sealed class DerelictPlan
{
    /// <summary>
    /// Its generation key in its orbit: its site's (the placement's seed for it) and which of the site's pieces it is. Its ID is made
    /// from these under its orbit world's key as it is set adrift (<see cref="Slice.Game.Roll.Wreck"/>), never from a count of sites.
    /// </summary>
    public ulong SiteKey;
    public int Piece;
    public string Name;
    /// <summary>The POI generator's site (poi-generator/data/orbit.txt) it comes from.</summary>
    public SpaceSiteDef Site;
    public PoiState State;
    public string Zone;
    public Structure Structure;
    public N.Vector3 Position;
    public N.Quaternion Rotation;
    /// <summary>What its container blocks hold (its hold, shared storage).</summary>
    public Bill Loot = new();
    /// <summary>Its way in from outside: a hull door, dead and shut, forced by hand (structure cells), if it has one.</summary>
    public Int3? Door;
    /// <summary>A capital ship's piece: what the hull builder made of it (its rooms, its dressing, its core's seat), else null.</summary>
    public Slice.Places.HullVessel.Result Hull;
    /// <summary>Its collision, worked out with the plan off the main thread (null: worked out as it is set adrift).</summary>
    public System.Collections.Generic.List<GalHack.Physics.ChunkColliders> Colliders;
}

/// <summary>
/// A system's wrecks near the world, from the POI generator's data: its
/// placement (<see cref="OrbitPlacement"/>: kinds, salvage grade, the "near" and "orbit" bands, a
/// bearing and a distance), and each kind built as real blocks (building's
/// structure model, on the 1 m grid) so it can be boarded, looted, salvaged block by block and claimed
/// with a core:
/// <list type="bullet">
/// <item>a capital ship (any site orbit.txt gives a "hull": derelict freighters, warships, drifting and generation hulks): the one hull builder the planet's crashed hulks are built by (HullVessel), adrift, its rooms dressed and lit</item>
/// <item>a broken station (broken, and any dead station or outpost: no live faction holds a system's orbit): modules on truss tubes, a hull door, one module torn off and drifting</item>
/// <item>a wreck field (field): hull fragments and loose cargo boxes tumbling apart</item>
/// <item>an escape pod cluster (field): pods that launched and were never picked up</item>
/// </list>
/// None has a core or power: no field holds any air in their doors, so their insides are vacuum,
/// nothing holds you to a floor, and any of them can be claimed.
/// Everything is seeded from the system's seed, so the same world always has the same wrecks.
/// </summary>
public static class Derelicts
{
    /// <summary>A wreck's ID: its plan's generation key under its orbit world's key, so the same plan round another body is another wreck.</summary>
    public static ulong IdOf(Slice.Game.WorldKey orbit, DerelictPlan p) => Slice.Game.Seeds.Seed(orbit, 0, Slice.Game.Roll.Wreck, (long)p.SiteKey, p.Piece);

    /// <summary>The places round a world, from its orbit's own seed (<see cref="OrbitZone.OrbitSeed"/>), a drive's wreck among them where it <see cref="NeedsDrive"/>.</summary>
    public static List<OrbitPoi> Over(PoiLibrary library, OrbitRules rules, StarSystem system, Orbiter world) =>
        OrbitPlacement.Place(library, OrbitZone.OrbitSeed(system, world), drive: NeedsDrive(rules, system, world));

    /// <summary>
    /// Whether a world gives no warp drive's metal to who has no drive yet: it lies neither in its own ground nor on a moon in its
    /// orbit world that a ship lands on and lifts off again, all a craft of thrusters reaches. A wreck then has to (owner, 9 Dec: "it
    /// should be possible to be able to develop and build flying structures, warp capability and fold capability, from any system in
    /// the game, being through salvage or mining").
    /// </summary>
    public static bool NeedsDrive(OrbitRules rules, StarSystem system, Orbiter world) =>
        !WorldManager.MoonsIn(rules, system, world).Where(m => !m.Spec.HighGravity).Append(world)
            .Any(b => b.Spec != null && DepositField.Holds(b.Spec).Contains(DepositKind.Starsilver));

    /// <summary>The wrecks of an orbit's places (<see cref="Over"/>), built: those over its world, the rest lying in other zones.</summary>
    public static List<DerelictPlan> Plan(PoiLibrary library, List<OrbitPoi> places, GlobeMap globe, double atmosphereRadius,
        OrbitRules rules, Catalogue catalogue, ItemCatalogue items, Slice.Places.Decor decor)
    {
        var plans = new List<DerelictPlan>();
        foreach (OrbitPoi poi in places)
        {
            if (!poi.Overhead) continue; // moons, belts and deep space are other zones
            var rng = new Rng(poi.Seed); // planned from its orbit's seed, which its body's anchor keys (OrbitZone.OrbitSeed)
            // The bearing is its longitude; its latitude from its seed, within the band.
            double latitude = (rng.Float() * 2 - 1) * rules.Wrecks.MaxLatitude;
            double x = poi.Bearing / 360.0 * globe.Width, z = (90 - latitude) / 180 * globe.Height;
            float above = Altitude(poi, rules.Wrecks);
            N.Vector3 centre = globe.Direction(x, z) * (float)(atmosphereRadius + above);
            List<DerelictPlan> pieces = poi.Site.Hull != null && library.Sites.TryGetValue(poi.Site.Hull, out SiteDef hull) ? Capital(library, hull, poi, catalogue, items, rules, decor) : poi.Site.Kind switch
            {
                "field" when poi.Site.Id.Contains("pod") => Pods(rng, poi, catalogue),
                "field" => Field(rng, poi, catalogue),
                _ => Station(rng, poi, catalogue),
            };
            // Pieces were laid out round the site's centre in its own frame: turn the whole site.
            N.Quaternion siteTurn = RandomTurn(rng);
            for (int i = 0; i < pieces.Count; i++)
            {
                DerelictPlan p = pieces[i];
                (p.SiteKey, p.Piece) = (poi.Seed, i);
                p.Site = poi.Site;
                p.State = poi.State;
                p.Zone = poi.Zone;
                p.Position = centre + N.Vector3.Transform(p.Position, siteTurn);
                p.Rotation = N.Quaternion.Normalize(siteTurn * p.Rotation);
                if (p.Loot.IsEmpty) Stock(p, rng, poi.Site, rules, items);
                plans.Add(p);
            }
        }
        return plans;
    }

    /// <summary>Metres above the atmosphere's top for a site: its band's range, nearer sites lower (orbit's band on a log scale).</summary>
    static float Altitude(OrbitPoi poi, OrbitRules.WreckRules r)
    {
        if (poi.Zone == "near")
        {
            float t = Math.Clamp((poi.RadiusKm - 200f) / 1800f, 0f, 1f);
            return r.Near[0] + (r.Near[1] - r.Near[0]) * t;
        }
        float u = Math.Clamp(MathF.Log(poi.RadiusKm / 1000f) / MathF.Log(30f), 0f, 1f);
        return r.Orbit[0] + (r.Orbit[1] - r.Orbit[0]) * u;
    }

    static N.Quaternion RandomTurn(Rng rng)
    {
        // A uniformly random orientation (Shoemake).
        double u1 = rng.Float(), u2 = rng.Float() * Math.Tau, u3 = rng.Float() * Math.Tau;
        double a = Math.Sqrt(1 - u1), b = Math.Sqrt(u1);
        return N.Quaternion.Normalize(new N.Quaternion((float)(a * Math.Sin(u2)), (float)(a * Math.Cos(u2)), (float)(b * Math.Sin(u3)), (float)(b * Math.Cos(u3))));
    }

    /// <summary>Fills a plan's hold (<see cref="OrbitRules.Hold"/>): a roll of its grade's table for each container block.</summary>
    static void Stock(DerelictPlan p, Rng rng, SpaceSiteDef site, OrbitRules rules, ItemCatalogue items)
    {
        int containers = p.Structure.Blocks().Count(b => p.Structure.TypeOf(b.block).IsContainer);
        rules.Hold(p.Loot, containers, _ => site.Salvage, site.Tags, rng, items);
    }

    // ---- Kinds ---------------------------------------------------------------------------------

    /// <summary>
    /// A capital ship adrift: the same plan the planet's crash sites have (poi-generator's CapitalHull, the site
    /// named by orbit.txt's "hull") built by the same hull builder (HullVessel) of the player's own blocks, its rooms
    /// dressed and lit, damaged as its state says, no core; its pieces float apart as the break left them. Its holds
    /// carry a few rolls of its salvage grade.
    /// </summary>
    static List<DerelictPlan> Capital(PoiLibrary library, SiteDef site, OrbitPoi poi, Catalogue catalogue, ItemCatalogue items, OrbitRules rules, Slice.Places.Decor decor)
    {
        SitePart part = site.Parts[0];
        CapitalHull.HullPlan plan = CapitalHull.Plan(library.Kits[site.Style], WorldProfile.Parse(part.Arg("tech", "mid")), CapitalHull.SpecOf(part), poi.Seed);
        var pieces = new List<DerelictPlan>();
        var rng = new Rng(Hash.Of(poi.Seed, 0x17));
        N.Vector3 first = plan.Pieces[0].Origin;
        List<Slice.Places.HullVessel.Result> built = Slice.Places.Hulks.Build(plan, catalogue, poi.State, poi.Seed, decor);
        for (int i = 0; i < built.Count; i++)
        {
            Slice.Places.HullVessel.Result hull = built[i];
            Structure s = hull.Structure;
            s.Name = poi.Site.Name + hull.Piece.Name;
            var p = new DerelictPlan
            {
                Name = s.Name, Structure = s,
                Position = hull.Piece.Origin - first, Rotation = hull.Piece.Rotation, Door = hull.Door, Hull = hull,
            };
            int containers = s.Blocks().Count(b => s.TypeOf(b.block).IsContainer);
            rules.Hold(p.Loot, Math.Min(24, containers / 12 + 2), _ => poi.Site.Salvage, poi.Site.Tags, rng, items);
            pieces.Add(p);
        }
        return pieces;
    }
    /// <summary>A broken station: a hub with an airlock, modules out on truss tubes, one module torn off and drifting.</summary>
    static List<DerelictPlan> Station(Rng rng, OrbitPoi poi, Catalogue catalogue)
    {
        var hub = new Cells(rng, "d8d4c8", accent: "1b263b");
        hub.Box(-3, 0, -3, 3, 4, 3, "hull", hollow: true);
        hub.Box(-2, 2, -2, 2, 2, 2, "deck");
        hub.Clear(-1, 2, -1, 0, 2, 0);
        hub.HullDoor(-3, 1); // in the wall no tube meets (the +x tube's wall stood across a door at x 3)
        foreach (var (x, z) in new[] { (-2, -2), (2, -2), (-2, 2) }) hub.Set(x, 1, z, "container", paint: "cargo");
        // Truss tubes out along -z and +x, a module on the -z one.
        hub.Tube(0, 2, -4, 0, 0, -1, 5);
        hub.Set(0, 2, -3, "door", open: true);
        hub.Box(-2, 0, -13, 2, 4, -9, "hull", hollow: true);
        hub.Set(0, 2, -9, "door", open: true);
        hub.Set(-1, 1, -11, "container", paint: "cargo");
        hub.Set(1, 1, -12, "container", paint: "cargo");
        hub.Tube(4, 2, 0, 1, 0, 0, 3); // torn off at its far end: a way in from open space
        hub.Set(3, 2, 0, "door", open: true);
        hub.Scars(8);
        DerelictPlan main = hub.Plan(poi.Site.Name, catalogue);
        // The torn-off module, its stub of tube open to space.
        var torn = new Cells(rng, "d8d4c8", accent: "1b263b");
        torn.Box(-2, -2, -2, 2, 2, 2, "hull", hollow: true);
        torn.Tube(-5, 0, 0, 1, 0, 0, 3);
        torn.Clear(-2, 0, 0, -2, 0, 0);
        torn.Set(1, -1, 1, "container", paint: "cargo");
        torn.Scars(4);
        DerelictPlan off = torn.Plan(poi.Site.Name + " (module)", catalogue);
        off.Position = new N.Vector3(26f, 6f, 9f);
        off.Rotation = N.Quaternion.CreateFromYawPitchRoll(0.6f, 0.4f, -0.3f);
        return new List<DerelictPlan> { main, off };
    }

    /// <summary>A wreck field: hull fragments and loose cargo boxes, scattered and tumbling apart.</summary>
    static List<DerelictPlan> Field(Rng rng, OrbitPoi poi, Catalogue catalogue)
    {
        var pieces = new List<DerelictPlan>();
        int n = 5 + rng.Between(0, 3);
        string colour = HullColour(rng);
        for (int i = 0; i < n; i++)
        {
            var f = new Cells(rng, colour);
            int size = 6 + rng.Between(0, 21);
            f.Clump(size);
            if (i % 2 == 0) f.Set(0, 1, 0, "container", paint: "cargo");
            DerelictPlan p = f.Plan($"{poi.Site.Name}: fragment {i + 1}", catalogue);
            double a = i * Math.Tau / n + rng.Float() * 0.5, r = 25 + rng.Float() * 70;
            p.Position = new N.Vector3((float)(Math.Cos(a) * r), (float)((rng.Float() - 0.5) * 40), (float)(Math.Sin(a) * r));
            p.Rotation = RandomTurn(rng);
            pieces.Add(p);
        }
        return pieces;
    }

    /// <summary>An escape pod cluster: a ring of pods, each a seat, a locker and a hatch.</summary>
    static List<DerelictPlan> Pods(Rng rng, OrbitPoi poi, Catalogue catalogue)
    {
        var pods = new List<DerelictPlan>();
        int n = 4 + rng.Between(0, 2);
        for (int i = 0; i < n; i++)
        {
            var p = new Cells(rng, "e85d04", accent: "2b2d42");
            p.Box(-1, 0, -2, 1, 2, 2, "hull", hollow: true);
            p.Set(0, 1, -2, "door");
            p.Set(0, 1, 0, "cockpit");
            p.Set(0, 1, 1, "container", paint: "cargo");
            p.Scars(1);
            DerelictPlan plan = p.Plan($"Escape pod {i + 1}", catalogue);
            plan.Door = new Int3(0, 1, -2);
            double a = i * Math.Tau / n;
            plan.Position = new N.Vector3((float)(Math.Cos(a) * 22), (float)((rng.Float() - 0.5) * 8), (float)(Math.Sin(a) * 22));
            plan.Rotation = RandomTurn(rng);
            pods.Add(plan);
        }
        return pods;
    }

    static string HullColour(Rng rng) => new[] { "8d99ae", "a3a380", "6c757d", "b08968", "7f8c8d" }[rng.Between(0, 4)];

    // ---- Building a layout as blueprint text ---------------------------------------------------

    /// <summary>A layout in progress: cells to block statements, written out as building's blueprint text and built by its own loader.</summary>
    sealed class Cells
    {
        readonly Rng _rng;
        readonly SortedDictionary<(int y, int z, int x), string> _cells = new();
        readonly string _hull, _accent;
        Int3? _door;

        public Cells(Rng rng, string hull, string accent = "2b2d42")
        {
            _rng = rng;
            _hull = hull;
            _accent = accent;
        }

        public void Set(int x, int y, int z, string type, string paint = null, string rot = null, bool open = false)
        {
            paint ??= type switch { "steel" or "hardened" => "hull", "glass" => null, _ => null };
            var line = new StringBuilder(type);
            if (rot != null) line.Append(" rot=").Append(rot);
            if (paint != null) line.Append(" paint=").Append(paint);
            if (open) line.Append(" open");
            _cells[(y, z, x)] = line.ToString();
        }

        public void Clear(int x0, int y0, int z0, int x1, int y1, int z1)
        {
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        _cells.Remove((y, z, x));
        }

        /// <summary>A box of a kind: "hull" (its shell; steel, hardened on the edges), "wall" or "deck" (inner steel).</summary>
        public void Box(int x0, int y0, int z0, int x1, int y1, int z1, string kind, bool hollow = false)
        {
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int edges = (x == x0 || x == x1 ? 1 : 0) + (y == y0 || y == y1 ? 1 : 0) + (z == z0 || z == z1 ? 1 : 0);
                        if (hollow && edges == 0) continue;
                        if (kind == "hull") Set(x, y, z, edges >= 2 ? "hardened" : "steel", edges >= 2 ? "trim" : "hull");
                        else Set(x, y, z, "steel", kind == "deck" ? "deck" : "wall");
                    }
        }

        /// <summary>A way in through a side wall: a hull door at floor height (dead, shut until it is forced).</summary>
        public void HullDoor(int wallX, int z)
        {
            Set(wallX, 1, z, "door", paint: "hazard");
            _door = new Int3(wallX, 1, z);
        }

        /// <summary>A square tube (3 by 3, a 1-cell passage) from a cell along an axis.</summary>
        public void Tube(int x, int y, int z, int dx, int dy, int dz, int length)
        {
            // The two axes across the tube.
            (int, int, int) p = dx != 0 ? (0, 1, 0) : (1, 0, 0), q = dz != 0 ? (0, 1, 0) : (0, 0, 1);
            if (dy != 0) (p, q) = ((1, 0, 0), (0, 0, 1));
            for (int i = 0; i < length; i++)
            {
                int cx = x + dx * i, cy = y + dy * i, cz = z + dz * i;
                for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++)
                    {
                        int px = cx + p.Item1 * a + q.Item1 * b, py = cy + p.Item2 * a + q.Item2 * b, pz = cz + p.Item3 * a + q.Item3 * b;
                        if (a == 0 && b == 0) _cells.Remove((py, pz, px));
                        else Set(px, py, pz, "steel", "trim");
                    }
            }
        }

        /// <summary>A hole torn through: the cells within a radius of a point gone.</summary>
        public void Hole(int x, int y, int z, int r)
        {
            for (int dy = -r; dy <= r; dy++)
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                        if (dx * dx + dy * dy + dz * dz <= r * r + 1) _cells.Remove((y + dy, z + dz, x + dx));
        }

        /// <summary>Old damage: a few shell cells knocked out (never a door, a seat or a box).</summary>
        public void Scars(int count)
        {
            var shell = _cells.Where(c => c.Value.StartsWith("steel") && c.Value.Contains("paint=hull")).Select(c => c.Key).ToList();
            for (int i = 0; i < count && shell.Count > 0; i++)
            {
                int k = _rng.Between(0, shell.Count - 1);
                _cells.Remove(shell[k]);
                shell.RemoveAt(k);
            }
        }

        /// <summary>A fragment: a random clump of plates and blocks grown from the origin.</summary>
        public void Clump(int size)
        {
            var at = new List<(int x, int y, int z)> { (0, 0, 0) };
            Set(0, 0, 0, "steel", "hull");
            while (_cells.Count < size)
            {
                var (x, y, z) = at[_rng.Between(0, at.Count - 1)];
                int d = _rng.Between(0, 5);
                (x, y, z) = d switch { 0 => (x + 1, y, z), 1 => (x - 1, y, z), 2 => (x, y + 1, z), 3 => (x, y - 1, z), 4 => (x, y, z + 1), _ => (x, y, z - 1) };
                if (Math.Abs(y) > 1) continue;
                if (_cells.ContainsKey((y, z, x))) continue;
                Set(x, y, z, _rng.Between(0, 3) == 0 ? "hardened" : "steel", _rng.Between(0, 2) == 0 ? "trim" : "hull");
                at.Add((x, y, z));
            }
        }

        public DerelictPlan Plan(string name, Catalogue catalogue)
        {
            var text = new StringBuilder();
            text.AppendLine("schema galhack.blueprint");
            text.AppendLine("version 1");
            text.AppendLine($"name \"{name}\"");
            text.AppendLine("grid large");
            text.AppendLine("mode capital");
            text.AppendLine("gravity off");
            text.AppendLine($"paint hull base={_hull} grime=3 texture=plates");
            text.AppendLine($"paint trim base={_accent} grime=3");
            text.AppendLine("paint wall base=4a4e69 grime=3");
            text.AppendLine("paint deck base=22223b grime=3 texture=ribbed");
            text.AppendLine("paint cargo base=e85d04 accent=2b2d42 pattern=stripes grime=3");
            text.AppendLine("paint hazard base=f4a100 accent=2b2d42 pattern=hazard grime=2");
            foreach (var ((y, z, x), what) in _cells)
                text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"block {x} {y} {z} {what}"));
            BlueprintData data = Blueprint.Parse(text.ToString());
            // A wreck has no core (that is what makes it a wreck): every other rule holds.
            List<string> errors = Blueprint.Validate(data, catalogue).Where(e => !e.StartsWith("no core")).ToList();
            if (errors.Count > 0) throw new InvalidOperationException($"wreck '{name}': " + string.Join("; ", errors.Take(5)));
            Structure s = Blueprint.Build(data, catalogue);
            s.BreakAll(Hash.Of(text.ToString()));
            s.DirtyChunks.Clear();
            return new DerelictPlan { Name = name, Structure = s, Rotation = N.Quaternion.Identity, Door = _door };
        }
    }
}
