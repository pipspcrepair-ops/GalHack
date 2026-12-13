using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Stars;
using Planets.Gen;
using PlanetSurface.Skies;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Vessels;

namespace Slice.Orbit;

/// <summary>A thing on a chart: a place found, a deposit, a mark of yours, on the map of <see cref="World"/>, the world it is on.</summary>
public sealed record ChartMark(string Key, string Label, double X, double Z, string Kind, WorldKey World);

/// <summary>A body or a place on the system map.</summary>
public sealed record SystemEntry(string Key, string Label, string Kind, float Size, float Orbit, float Bearing, string Note = "", string Parent = null, float Width = 0f);

/// <summary>A catalogue star on the galaxy map: where it lies from you on the map (ly, east along the disc and south), how far off the plane, how far in all, and its direction in the sky.</summary>
public sealed record StarEntry(int Id, string Name, StarKind Kind, float X, float Z, float Height, float Light, bool Home, System.Numerics.Vector3 Direction);

/// <summary>
/// What the Sleepers know, held by their faction record (ARCHITECTURE.md 3: star charts and marks are the faction's, shared by every
/// sleeper): the map levels show only this. Every mark is on one world's map and shown only there. Places on the planet are found
/// by going near them, deposits by the compass finding them, wrecks by flying within sight of them, and your own marks by making them.
/// The galaxy map shows the stars charted: where you have been and the neighbours in jump range of
/// it, measured in true 3D (design: every game begins on a border world at the galaxy's rim, and
/// each jump reveals more). The sky shows every star; only a chart names them.
/// </summary>
public sealed class Charts
{
    readonly Dictionary<(WorldKey, string), ChartMark> _marks = new();
    readonly Dictionary<ulong, List<SystemEntry>> _wrecks = new();
    readonly HashSet<(ulong, string)> _seenWrecks = new();

    /// <summary>How near you must be to find a place on the planet, m, and to make out a wreck in space.</summary>
    public const float PlaceRange = 500f, WreckRange = 3000f;

    /// <summary>Every mark on every world's map.</summary>
    public IEnumerable<ChartMark> Marks => _marks.Values;

    /// <summary>What is charted on one world's map.</summary>
    public IEnumerable<ChartMark> On(WorldKey world) => _marks.Values.Where(m => m.World == world);

    /// <summary>What is charted of a kind on one world's map.</summary>
    public IEnumerable<ChartMark> OfKind(string kind, WorldKey world) => On(world).Where(m => m.Kind == kind);

    /// <summary>Whether something is on a world's chart.</summary>
    public bool Has(WorldKey world, string key) => _marks.ContainsKey((world, key));

    /// <summary>The wrecks found so far in a system (its root's key), on its system map (each names the body whose orbit it is in as its parent).</summary>
    public IReadOnlyList<SystemEntry> WrecksAt(ulong system) => _wrecks.TryGetValue(system, out var list) ? list : Array.Empty<SystemEntry>();

    /// <summary>How many wrecks are charted, at every star.</summary>
    public int WreckCount => _wrecks.Values.Sum(l => l.Count);

    /// <summary>A wreck's key on the charts: its own ID's (made under its orbit world's key, so no two wrecks anywhere share one).</summary>
    public static string WreckKey(Vessel wreck) => Seeds.Record(wreck.Id);

    /// <summary>The systems been to (their roots' keys), whose neighbours are charted.</summary>
    public readonly HashSet<ulong> Visited = new();

    /// <summary>Whether a catalogue star is charted: its system been to, or one jump from one that has.</summary>
    public bool Charted(Galaxy galaxy, int star) =>
        Visited.Contains(Anchor.Root(galaxy, star).Key) || galaxy.Neighbours(star, Lanes.Range).Exists(n => Visited.Contains(Anchor.Root(galaxy, n).Key));

    /// <summary>Finds something on a world's map. True the first time.</summary>
    public bool Find(WorldKey world, string key, string label, double x, double z, string kind)
    {
        if (_marks.ContainsKey((world, key))) return false;
        _marks[(world, key)] = new ChartMark(key, label, x, z, kind, world);
        return true;
    }

    /// <summary>Your own mark on a world's map, shared with every sleeper: <paramref name="id"/> is its ID, made in play (its world's next count).</summary>
    public ChartMark Mark(WorldKey world, double x, double z, ulong id)
    {
        var m = new ChartMark(Seeds.Record(id), $"MARK {OfKind("mark", world).Count() + 1}", x, z, "mark", world);
        _marks[(world, m.Key)] = m;
        return m;
    }

    /// <summary>Takes down one of your own marks (nothing else on the chart can be removed).</summary>
    public bool Unmark(ChartMark m) => m.Kind == "mark" && _marks.Remove((m.World, m.Key));

    /// <summary>Places on a world come onto its chart as you come near them (map metres, torus distance).</summary>
    public void LookAround(WorldKey world, IEnumerable<(string key, string label, double x, double z)> places, double x, double z, double width, double height)
    {
        foreach (var (key, label, px, pz) in places)
        {
            double dx = Math.Abs(px - x), dz = Math.Abs(pz - z);
            dx = Math.Min(dx, width - dx);
            dz = Math.Min(dz, height - dz);
            if (dx * dx + dz * dz <= PlaceRange * PlaceRange) Find(world, key, label, px, pz, "place");
        }
    }

    /// <summary>A wreck comes onto the system map once you are within sight of it.</summary>
    public bool SeeWreck(ulong system, string key, string label, float distance, float orbit, float bearing, string kind, string parent)
    {
        if (distance > WreckRange || !_seenWrecks.Add((system, key))) return false;
        if (!_wrecks.TryGetValue(system, out var list)) _wrecks[system] = list = new List<SystemEntry>();
        list.Add(new SystemEntry(key, label, kind, 0.02f, orbit, bearing, Parent: parent));
        return true;
    }

    /// <summary>
    /// Everything in a system at a moment, from the model on the shared clock: the star, every
    /// world, belt and moon. A body round the star stands at its true bearing, its distance out
    /// eased so the inner worlds don't all sit on the star, and <see cref="SystemEntry.Width"/> is
    /// a belt's width on the same scale. A moon names what it circles (<see cref="SystemEntry.Parent"/>):
    /// its true bearing round that, and for <see cref="SystemEntry.Orbit"/> its place out, nearest first.
    /// </summary>
    public static List<SystemEntry> Bodies(StarSystem system, double days, string star = "Star")
    {
        double farthest = 0;
        foreach (Orbiter b in system.Bodies)
            if (b.Parent == system.Star) farthest = Math.Max(farthest, b.Orbit + b.BeltWidth * 0.5);
        float Out(double r) => (float)Math.Sqrt(Math.Max(r, 0.0) / farthest) * 0.95f;
        Dictionary<Orbiter, string> keys = Keys(system);
        var list = new List<SystemEntry> { new("star", star, "star", 0.5f, 0f, 0f, $"{system.Luminosity:0.##} suns, {system.Bodies.Count - 1} bodies") };
        foreach (Orbiter b in system.Bodies)
        {
            if (b.Kind == OrbiterKind.Star) continue;
            string kind = b == system.Home ? "world" : b.Kind switch { OrbiterKind.GasGiant => "giant", OrbiterKind.Moon => "moon", OrbiterKind.Belt => "belt", _ => "planet" };
            string label = Tidy(b.Name);
            float size = (float)Math.Clamp(b.Radius / 12000.0, 0.03, 0.3);
            if (b.Parent == system.Star)
            {
                D3 p = system.Position(b, days);
                float out0 = Out(Math.Sqrt(p.X * p.X + p.Z * p.Z));
                float width = b.Kind == OrbiterKind.Belt ? Out(b.Orbit + b.BeltWidth * 0.5) - Out(b.Orbit - b.BeltWidth * 0.5) : 0f;
                list.Add(new SystemEntry(keys[b], label, kind, size, out0, (float)Math.Atan2(p.Z, p.X), Facts(b, system), null, width));
            }
            else
            {
                D3 p = system.Position(b, days) - system.Position(b.Parent, days);
                int place = 0;
                foreach (Orbiter o in system.Under(b.Parent))
                    if (o.Orbit < b.Orbit) place++;
                list.Add(new SystemEntry(keys[b], label, kind, size, place, (float)Math.Atan2(p.Z, p.X), Facts(b, system), keys[b.Parent]));
            }
        }
        return list;
    }

    /// <summary>Every body's key on the system map: "star", "world" (the orbit world), every other body its anchor's key.</summary>
    public static Dictionary<Orbiter, string> Keys(StarSystem system)
    {
        var keys = new Dictionary<Orbiter, string> { [system.Star] = "star", [system.Home] = "world" };
        foreach (Orbiter b in system.Bodies)
            keys.TryAdd(b, $"{b.Anchor.Key:x16}");
        return keys;
    }

    /// <summary>The body with a key on the system map, or null.</summary>
    public static Orbiter BodyOf(StarSystem system, string key) => key == null ? null : Keys(system).FirstOrDefault(k => k.Value == key).Key;

    /// <summary>A body's key on the system map, or null.</summary>
    public static string KeyOf(StarSystem system, Orbiter body) => body != null && Keys(system).TryGetValue(body, out string key) ? key : null;

    /// <summary>A body's name for a chart: its name without its article, capitalised ("a moon of world 2" is Moon of world 2).</summary>
    public static string Tidy(string name)
    {
        string n = name;
        foreach (string lead in new[] { "the ", "a " })
            if (n.StartsWith(lead, StringComparison.Ordinal)) n = n[lead.Length..];
        return char.ToUpperInvariant(n[0]) + n[1..];
    }

    /// <summary>What the model knows of a body, for the side of the map.</summary>
    static string Facts(Orbiter b, StarSystem system)
    {
        string where = b.Parent == system.Star ? $"{b.Orbit / StarSystem.AuMetres:0.0} AU · YEAR {b.Period:0} d" : $"{b.Orbit / 1000.0:0} km · {Tidy(b.Parent.Name)} · MONTH {b.Period:0.0} d";
        string held = b.Deposits.Count == 0 ? "" : ", " + string.Join(", ", b.Deposits.ConvertAll(d => d.Replace('-', ' ')));
        return $"{where}, {b.Temperature:0} K{held}";
    }

    /// <summary>Every catalogue star on the galaxy map: those whose systems have been to, and their neighbours in jump range.</summary>
    public List<int> Shown(Galaxy galaxy)
    {
        var shown = new HashSet<int>();
        for (int i = 0; i < galaxy.Stars.Length; i++)
            if (Visited.Contains(Anchor.Root(galaxy, i).Key))
            {
                shown.Add(i);
                shown.UnionWith(galaxy.Neighbours(i, Lanes.Range));
            }
        return shown.ToList();
    }

    /// <summary>A star and its real neighbours within one fold drive jump, nearest first, read from the catalogue and the sky seen from there.</summary>
    public static List<StarEntry> Stars(Galaxy galaxy, SkyView sky, int here)
    {
        Star home = galaxy.Stars[here];
        var list = new List<StarEntry> { new(here, galaxy.Name(here), home.Kind, 0f, 0f, 0f, 0f, true, default) };
        foreach (int id in galaxy.Neighbours(here))
        {
            System.Numerics.Vector3 v = galaxy.Stars[id].Position - home.Position;
            list.Add(new StarEntry(id, galaxy.Name(id), galaxy.Stars[id].Kind, v.X, v.Z, v.Y, v.Length(), false, sky.Direction[id]));
        }
        return list;
    }
}

/// <summary>
/// The galaxy map's view: a camera turning round a point in the galaxy, at a distance. Pure
/// arithmetic, so the map's picking and its tests need no engine.
/// </summary>
public sealed class GalaxyMapView
{
    public System.Numerics.Vector3 Focus;
    public double Yaw = 0.5, Pitch = 0.55;
    public double Distance = 96;

    /// <summary>Nearest and farthest the camera stands from what it turns round, ly: the last wheel step in opens the star.</summary>
    public const double Closest = 14, Widest = 1500;

    public bool AtClosest => Distance <= Closest * 1.001;

    /// <summary>Where a point of the galaxy falls, in pixels from the view's middle, with a focal length in pixels. False behind the camera.</summary>
    public bool Project(System.Numerics.Vector3 p, float focal, out System.Numerics.Vector2 at, out float depth)
    {
        System.Numerics.Vector3 v = p - Focus;
        float cy = (float)Math.Cos(Yaw), sy = (float)Math.Sin(Yaw), cp = (float)Math.Cos(Pitch), sp = (float)Math.Sin(Pitch);
        float x = cy * v.X - sy * v.Z, z = sy * v.X + cy * v.Z;
        float y = cp * v.Y - sp * z, toward = sp * v.Y + cp * z;
        depth = (float)Distance - toward;
        at = default;
        if (depth < 1f) return false;
        at = new System.Numerics.Vector2(focal * x / depth, -focal * y / depth);
        return true;
    }

    /// <summary>A drag: across turns it round the galaxy's axis, up and down tips it, never past the pole.</summary>
    public void Turn(float dx, float dy)
    {
        Yaw += dx * 0.006;
        Pitch = Math.Clamp(Pitch + dy * 0.006, -1.5, 1.5);
    }

    public void Zoom(int steps) => Distance = Math.Clamp(Distance * Math.Pow(1.25, steps), Closest, Widest);

    /// <summary>Free move along the galaxy's plane: the map follows the pointer by pixels (middle drag), whatever the turn.</summary>
    public void Slide(float dx, float dy, float focal)
    {
        float sp = (float)Math.Sin(Pitch);
        if (Math.Abs(sp) < 0.15f) sp = sp < 0f ? -0.15f : 0.15f;
        float g = -dx * (float)Distance / focal, f = -dy * (float)Distance / (focal * sp);
        float cy = (float)Math.Cos(Yaw), sy = (float)Math.Sin(Yaw);
        Focus += new System.Numerics.Vector3(cy, 0f, -sy) * g + new System.Numerics.Vector3(sy, 0f, cy) * f;
        float r = new System.Numerics.Vector2(Focus.X, Focus.Z).Length();
        if (r > 560f) Focus = new System.Numerics.Vector3(Focus.X * 560f / r, Focus.Y, Focus.Z * 560f / r);
    }
}

/// <summary>
/// The world map's view of the torus: where the middle of the panel is on the map, and how many
/// metres one pixel covers. Dragging moves it, the wheel zooms it, and it wraps both ways, so a
/// point near the seam shows beside what is across it.
/// </summary>
public sealed class WorldMapView
{
    public readonly double Width, Height;
    public double CentreX, CentreZ;

    /// <summary>Metres a pixel, from showing the whole map to a close look.</summary>
    public double MetresPerPixel;

    public const double Closest = 2.0;

    public WorldMapView(double width, double height, double fitMetresPerPixel)
    {
        Width = width;
        Height = height;
        MetresPerPixel = _widest = fitMetresPerPixel;
    }

    readonly double _widest;

    static double Wrap(double v, double span)
    {
        double r = v % span;
        return r < 0 ? r + span : r;
    }

    static double Nearest(double d, double span)
    {
        d = Wrap(d, span);
        return d > span / 2 ? d - span : d;
    }

    /// <summary>The panel's height in pixels: north-south the view stops at the poles (the map's top and bottom edges), so it needs to know how tall it shows.</summary>
    public double PanelHeight;

    /// <summary>Keeps the view between the poles: a map shorter than the panel sits with the equator across the middle.</summary>
    public void Settle()
    {
        double half = PanelHeight * MetresPerPixel / 2;
        CentreZ = half * 2 >= Height ? Height / 2 : Math.Clamp(CentreZ, half, Height - half);
        CentreX = Wrap(CentreX, Width);
    }

    /// <summary>A map point in panel pixels from the panel's centre: east-west the copy of it nearest the centre, north-south the one map (the poles are its ends).</summary>
    public (double px, double py) ToView(double x, double z) => (Nearest(x - CentreX, Width) / MetresPerPixel, (z - CentreZ) / MetresPerPixel);

    /// <summary>The map point under a pixel from the panel's centre (north-south it may fall past a pole: <see cref="Past"/>).</summary>
    public (double x, double z) FromView(double px, double py) => (Wrap(CentreX + px * MetresPerPixel, Width), CentreZ + py * MetresPerPixel);

    /// <summary>Whether a north-south map position is off the map, past a pole.</summary>
    public bool Past(double z) => z < 0 || z > Height;

    /// <summary>Drags the map by pixels.</summary>
    public void Drag(double px, double py)
    {
        CentreX = CentreX - px * MetresPerPixel;
        CentreZ -= py * MetresPerPixel;
        Settle();
    }

    /// <summary>Zooms in (a step of the wheel up) or out, holding the middle.</summary>
    public void Zoom(int steps)
    {
        MetresPerPixel = Math.Clamp(MetresPerPixel * Math.Pow(1.25, steps), Closest, _widest);
        Settle();
    }

    public bool AtClosest => MetresPerPixel <= Closest * 1.001;
    public bool AtWidest => MetresPerPixel >= _widest * 0.999;
}
