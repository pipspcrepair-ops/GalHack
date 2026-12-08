using System;
using System.Collections.Generic;
using Godot;
using PlanetSurface.Poi;
using Wildlife;
using Rng = Wildlife.Rng;

namespace Slice.Surface;

/// <summary>
/// Ground that some of the world's own kinds keep to: the places' holders about their places
/// (the growth's Hollows round a place it took, twisted beasts round their den, machines round the
/// place they keep), so what holds a place shows on the ground outside it before you go in. As you
/// come within reach of one, a few of its kinds are kept about it, out of your sight, each with
/// the haunt as its home, so they keep to it as a herd keeps to its range.
/// </summary>
public partial class WildlifePatch
{
    /// <summary>One haunt: its middle (the zone's frame, canonical), how far round it they keep, its kinds and how many of them.</summary>
    public sealed class Haunt
    {
        public Vector3 At;
        public float Radius;
        public readonly List<Species> Kinds = new();
        public int Want;
        public string Why = "";
    }

    readonly List<Haunt> _haunts = new();
    /// <summary>The places whose haunts are in: each as soon as it has been built (PoiBuilds).</summary>
    readonly HashSet<PoiSite> _haunted = new();
    long _hauntRolls;

    /// <summary>How far from a haunt its kinds are brought in at most, beyond its own radius, m.</summary>
    const float HauntReach = 30f;

    /// <summary>Kinds brought to haunts so far (tests).</summary>
    public int Haunted { get; private set; }

    /// <summary>Every haunt of this world (made once, on first asking).</summary>
    public IReadOnlyList<Haunt> Haunts
    {
        get
        {
            MakeHaunts();
            return _haunts;
        }
    }

    void MakeHaunts()
    {
        if (_planet == null || Life == null) return;
        foreach (PoiSite site in _planet.Pois)
            if (site.Built != null && _haunted.Add(site)) _haunts.AddRange(HauntsOf(new[] { site }, Life));
    }

    /// <summary>The haunts of a world's places: round each place the growth took, each beasts' den and each place machines keep, its holders (pure; tests).</summary>
    public static List<Haunt> HauntsOf(IEnumerable<PoiSite> sites, WorldLife life)
    {
        var haunts = new List<Haunt>();
        foreach (PoiSite site in sites)
        {
            if (site.Built is not { } inst) continue;
            var plan = new PoiPlan();
            Places.PlaceFauna.HoldersOf(inst, life, plan);
            int want = plan.Holder switch { PlaceHolder.Hollows => 5, PlaceHolder.Beasts => 3, PlaceHolder.Machines => 2, _ => 0 };
            var lo = site.Footprint.Min;
            var hi = site.Footprint.Max;
            float hx = (hi.X - lo.X + 1) * 0.5f, hz = (hi.Z - lo.Z + 1) * 0.5f;
            Haunt Round(int n, string why, IEnumerable<Species> kinds)
            {
                var h = new Haunt
                {
                    At = new Vector3((lo.X + hi.X + 1) * 0.5f, 0f, (lo.Z + hi.Z + 1) * 0.5f),
                    Radius = MathF.Sqrt(hx * hx + hz * hz) + 6f,
                    Want = n,
                    Why = why,
                };
                // Only what walks the open: anything that can't is kept indoors.
                foreach (Species s in kinds) if (!s.Flies) h.Kinds.Add(s);
                return h;
            }
            if (want > 0 && plan.Holders.Count > 0 && Round(want, $"{plan.Holder} of {site.Name}", plan.Holders) is { Kinds.Count: > 0 } held) haunts.Add(held);
            // The growth took it, whoever else holds it now: its Hollows keep the ground round it too, always.
            if (plan.Holder != PlaceHolder.Hollows && plan.Hollows.Count > 0 && Round(4, $"Hollows of {site.Name}", plan.Hollows) is { Kinds.Count: > 0 } hollows) haunts.Add(hollows);
        }
        return haunts;
    }

    /// <summary>
    /// Every few seconds, the haunts near a point short of their kinds get one group more: put down round
    /// the haunt (outside its place, on open ground), away from everyone and out of sight, their home
    /// the haunt. Nothing appears where the eye is looking, as with every refill.
    /// </summary>
    void Haunting(Keeping k, float dt)
    {
        LifePatch p = k.Patch;
        if (_frozen || p == null) return;
        if ((k.HauntClock += dt) < 4f) return;
        k.HauntClock = 0f;
        MakeHaunts();
        if (_haunts.Count == 0) return;
        Vector3 youZone = Nearest(k.At, p), you = p.PatchLocal(youZone);
        float edge = p.Half - 20f;
        foreach (Haunt h in _haunts)
        {
            Vector3 at = p.PatchLocal(_planet.NearestCopy(h.At, youZone));
            float away = WildSim.Flat(at - you).Length();
            if (away > AroundYou + h.Radius || MathF.Abs(at.X) > edge || MathF.Abs(at.Z) > edge) continue;
            int there = 0;
            foreach (Creature c in p.Sim.Creatures)
                if (!c.Removed && !c.Dead && h.Kinds.Contains(c.Species.Adult ?? c.Species) && WildSim.Flat(c.Position - at).Length() < h.Radius + HauntReach + 20f) there++;
            if (there >= h.Want) continue;
            var rng = Rng.For(Life.Seed, "haunt", ++_hauntRolls);
            Species s = h.Kinds[rng.Int(0, h.Kinds.Count - 1)];
            int count = Math.Min(h.Want - there, Math.Max(1, rng.Int(Math.Min(s.GroupMin, 3), Math.Min(3, s.GroupMax))));
            if (PutAt(p, s, count, at, h.Radius, h.Radius + HauntReach, rng) is { Count: > 0 } group)
            {
                foreach (Creature c in group) c.Home = at;
                Keep(group);
                Haunted += group.Count;
            }
        }
    }

    Dictionary<(int, int), List<(Vector3 Mid, float Hx, float Hz)>> _footprints;
    const float FootCell = 64f;

    /// <summary>
    /// Whether a point (zone frame) is on a place's ground: inside its footprint or within a margin
    /// of it. Nothing that walks is put down there, standing or not: it would start inside its walls.
    /// </summary>
    public bool OnPlace(Vector3 zone, float margin)
    {
        if (_planet == null) return false;
        if (_footprints == null)
        {
            _footprints = new();
            foreach (PoiSite site in _planet.Pois)
            {
                var lo = site.Footprint.Min;
                var hi = site.Footprint.Max;
                var mid = new Vector3((lo.X + hi.X + 1) * 0.5f, 0f, (lo.Z + hi.Z + 1) * 0.5f);
                float hx = (hi.X - lo.X + 1) * 0.5f, hz = (hi.Z - lo.Z + 1) * 0.5f;
                for (int x = (int)MathF.Floor((mid.X - hx - 8f) / FootCell); x <= (int)MathF.Floor((mid.X + hx + 8f) / FootCell); x++)
                for (int z = (int)MathF.Floor((mid.Z - hz - 8f) / FootCell); z <= (int)MathF.Floor((mid.Z + hz + 8f) / FootCell); z++)
                {
                    if (!_footprints.TryGetValue((x, z), out var list)) _footprints[(x, z)] = list = new();
                    list.Add((mid, hx, hz));
                }
            }
        }
        Vector3 w = _planet.Canonical(zone);
        if (!_footprints.TryGetValue(((int)MathF.Floor(w.X / FootCell), (int)MathF.Floor(w.Z / FootCell)), out var near)) return false;
        foreach (var (mid, hx, hz) in near)
            if (MathF.Abs(w.X - mid.X) <= hx + margin && MathF.Abs(w.Z - mid.Z) <= hz + margin) return true;
        return false;
    }

    /// <summary>A group put down in a ring round a point (a patch's frame), on open ground, out of everyone's way and sight; the group, or null.</summary>
    List<Creature> PutAt(LifePatch p, Species s, int count, Vector3 center, float inner, float outer, Rng rng)
    {
        float spread = p.Sim.GroupRadius(s, count), edge = p.Half - 20f;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            float a = rng.Range(0f, MathF.Tau), r = rng.Range(inner, MathF.Max(inner + 1f, outer));
            var at = new Vector3(center.X + MathF.Cos(a) * r, 0f, center.Z + MathF.Sin(a) * r);
            if (MathF.Abs(at.X) > edge || MathF.Abs(at.Z) > edge || !Open(p, s, at, spread) || !Clear(p, at, spread)) continue;
            Vector3 spot = p.Sim.FreeSpot(at, rng);
            if (!Open(p, s, spot, 0f)) continue;
            List<Creature> group = p.Sim.SpawnGroup(s, spot, count, q => Clear(p, q, 0f) && Open(p, s, q, 0f));
            if (group.Count > 0) return group;
        }
        return null;
    }
}
