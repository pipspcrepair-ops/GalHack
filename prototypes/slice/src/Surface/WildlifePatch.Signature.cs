using System;
using System.Collections.Generic;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Wildlife;

namespace Slice.Surface;

/// <summary>
/// The world's own kinds (what its fall, theme and era left walking it: <see cref="WorldSignature"/>)
/// at their haunts as you go: the Changed clumped round town edges and ruins, soldiers and machines
/// patrolling the roads, pilgrims walking them, scavengers picking at ruins, frenzied packs out in the
/// open. A few groups are kept within reach of you, out of your sight, more by night for the kinds
/// that come out then; each keeps to where it was put (a patrol walks its road), so something of the
/// world's own turns up every few minutes of walking, wherever the land is.
/// </summary>
public partial class WildlifePatch
{
    /// <summary>
    /// A world's story for the bestiary, from its roll: how it fell (and the fall's group), its
    /// theme, its creeds and presences, whether anyone lives on it now, its eras and its paint.
    /// </summary>
    public static void Story(WorldConditions w, WorldRoll roll, WorldProfile profile, WorldReading reading)
    {
        if (roll != null)
        {
            if (roll.One(LayerKind.Fall) is { } fall)
            {
                w.Fall = fall.Id;
                w.FallGroup = fall.Group ?? "";
            }
            w.Theme = roll.Theme?.Id ?? "";
            foreach (WorldLayer l in roll.Rolled)
                if (l.Kind is LayerKind.Creed or LayerKind.Presence) w.Story.Add($"{l.Kind.ToString().ToLowerInvariant()}.{l.Id}");
            w.Peopled = roll.Fact("people") != "none";
        }
        if (profile != null)
        {
            w.Before = (int)profile.Before;
            w.Now = (int)profile.Now;
            if (!profile.Inhabited) w.Peopled = false;
        }
        if (reading?.Paint is { } paint)
            foreach (Rgb c in new[] { paint.Main, paint.Accent, paint.Roof, paint.Cloth, paint.Light })
                w.Paint.Add(new Color(c.R / 255f, c.G / 255f, c.B / 255f).Lerp(new Color(0.55f, 0.53f, 0.5f), Math.Clamp(paint.Fade * 0.5f, 0f, 0.5f)));
    }

    /// <summary>Where the world's own kinds keep to, by kind of ground: round living places, round ruins, along its roads.</summary>
    sealed class Anchors
    {
        public readonly List<(Vector3 At, float Radius)> Town = new(), Ruins = new();
        /// <summary>Each road as its points, 4 m apart (zone frame, canonical).</summary>
        public readonly List<List<Vector3>> Roads = new();
    }

    Anchors _anchors;

    /// <summary>A patrol: a herd walking a road, its home moved on along it as it gets there.</summary>
    sealed class Patrol
    {
        public Herd Herd;
        public LifePatch Patch;
        public List<Vector3> Road;
        public int At, Step;
    }

    readonly List<Patrol> _patrols = new();
    long _ownRolls;

    /// <summary>
    /// What the world's own haunts and homes put down, by ID: kept apart from the wild's numbers, never let go to make room for
    /// animals, wherever it is carried (each patch it comes into makes it again under its ID).
    /// </summary>
    readonly HashSet<ulong> _kept = new();

    internal bool Kept(Creature c) => _kept.Contains(c.Born);

    internal void Keep(List<Creature> group)
    {
        if (group == null) return;
        foreach (Creature c in group) _kept.Add(c.Born);
        if (_kept.Count > 400) _kept.IntersectWith(Living());
    }

    /// <summary>The IDs of every creature alive in the world's patches.</summary>
    IEnumerable<ulong> Living()
    {
        foreach (LifePatch p in _patches)
        foreach (Creature c in p.Sim.Creatures)
            if (!c.Removed && !c.Dead) yield return c.Born;
    }

    /// <summary>How far the nearest haunt of each kind is from you, m (tests).</summary>
    public string NearestHaunts()
    {
        _anchors ??= MakeAnchors();
        Vector3 you = Zone.Focus();
        float Near(IEnumerable<Vector3> at) { float best = float.MaxValue; foreach (Vector3 a in at) best = MathF.Min(best, WildSim.Flat(_planet.NearestCopy(a, you) - you).Length()); return best; }
        var roads = new List<Vector3>();
        foreach (List<Vector3> r in _anchors.Roads) roads.AddRange(r);
        return $"town {Near(_anchors.Town.ConvertAll(t => t.At)):F0} m, ruins {Near(_anchors.Ruins.ConvertAll(t => t.At)):F0} m, road {Near(roads):F0} m";
    }

    /// <summary>The world's anchors for its own kinds, counted (tests).</summary>
    public string AnchorCounts
    {
        get
        {
            _anchors ??= MakeAnchors();
            return $"{_anchors.Town.Count} living places, {_anchors.Ruins.Count} ruins, {_anchors.Roads.Count} roads";
        }
    }

    /// <summary>Groups of the world's own kinds brought to their haunts so far, by kind of haunt (tests).</summary>
    public readonly Dictionary<string, int> OwnBrought = new();

    Anchors MakeAnchors()
    {
        var a = new Anchors();
        if (_planet == null) return a;
        foreach (PoiSite site in _planet.Pois)
        {
            if (!site.Laid) continue;
            var lo = site.Footprint.Min;
            var hi = site.Footprint.Max;
            float hx = (hi.X - lo.X + 1) * 0.5f, hz = (hi.Z - lo.Z + 1) * 0.5f;
            var at = new Vector3((lo.X + hi.X + 1) * 0.5f, 0f, (lo.Z + hi.Z + 1) * 0.5f);
            float r = MathF.Sqrt(hx * hx + hz * hz);
            bool living = site.State == PoiState.Active || site.Family.Tags.Contains("settlement");
            (living ? a.Town : a.Ruins).Add((at, r));
        }
        if (_planet.Infra is { } net)
        {
            foreach (var ruin in net.Ruins)
            {
                var (cx, cz) = ruin.Center;
                a.Ruins.Add((new Vector3((float)cx, 0f, (float)cz), 10f));
            }
            // A wreck is picked over like a ruin: the smallest circle round its footprint.
            foreach (var w in net.Wrecks)
            {
                var (wx, wz) = w.World(w.Width * 0.5f, w.Length * 0.5f);
                a.Ruins.Add((new Vector3((float)wx, 0f, (float)wz), MathF.Sqrt(w.Width * w.Width + w.Length * w.Length) * 0.5f));
            }
            foreach (var lot in net.Lots)
                a.Ruins.Add((new Vector3((float)((lot.X0 + lot.X1) * 0.5), 0f, (float)((lot.Z0 + lot.Z1) * 0.5)), 14f));
            foreach (var route in net.Routes)
            {
                if (route.Kind == PlanetSurface.Infra.RouteKind.Rail || route.X.Length < 4) continue;
                var road = new List<Vector3>(route.X.Length / 5 + 1);
                for (int i = 0; i < route.X.Length; i += 5) road.Add(new Vector3((float)route.X[i], 0f, (float)route.Z[i]));
                a.Roads.Add(road);
            }
        }
        return a;
    }

    /// <summary>The world's own kinds alive near you (a patch's frame).</summary>
    int OwnNear(LifePatch p, Vector3 you, WorldSignature sig)
    {
        int n = 0;
        foreach (Creature c in p.Sim.Creatures)
            if (!c.Removed && !c.Dead && sig.Is(c.Species) && WildSim.Flat(c.Position - you).Length() < AroundYou) n++;
        return n;
    }

    /// <summary>
    /// Every few seconds, once a point has moved on: if fewer of the world's own kinds than it keeps are
    /// within reach of it, a group of one (by its weight) comes to one of its haunts near it (by the
    /// kind's own leaning, among those there are), out of sight, and keeps to it. Each point's patrols,
    /// homes and ruins are kept with it.
    /// </summary>
    void Own(Keeping k, float dt)
    {
        LifePatch p = k.Patch;
        if (_frozen || p == null) return;
        if ((k.OwnClock += dt) < 3f) return;
        k.OwnClock = 0f;
        Vector3 youZone = Nearest(k.At, p), you = p.PatchLocal(youZone);
        if (p.Round[0] == k) StepPatrols(p);
        Homes(p, youZone);
        Ruins(p, youZone);
        WorldSignature sig = Life.Signature;
        if (sig.Empty) return;
        SignatureTables t = Life.Data.Signature;
        // The way they are going: the world's own are met ahead of them, coming into sight as they go (standing, ahead of the view).
        Vector3 moved = WildSim.Flat(youZone - Nearest(k.OwnLast, youZone));
        if (moved.Length() > 2f) k.Heading = moved.Normalized();
        else if (k.Heading == Vector3.Zero) k.Heading = WildSim.Flat(k.Sleeper.Target.Forward) is { } look && look.LengthSquared() > 1e-4f ? look.Normalized() : Vector3.Forward;
        k.OwnLast = youZone;
        Vector3 heading = k.Heading;
        bool night = p.Sim.Clock.IsNight;
        float total = 0f, groupSum = 0f, nightSum = 0f;
        foreach (var one in sig.Kinds)
        {
            total += one.Weight;
            groupSum += one.Weight * (one.Species.GroupMin + one.Species.GroupMax) * 0.5f;
            nightSum += one.Weight * one.Kind.Night;
        }
        if (total <= 0f) return;
        float want = t.Want * groupSum / total * (night ? nightSum / total : 1f);
        if (OwnNear(p, you, sig) >= want) return;
        var rng = Rng.For(Life.Seed, "own", ++_ownRolls);
        float pick = rng.Range(0f, total);
        var kind = sig.Kinds[^1];
        foreach (var one in sig.Kinds)
            if ((pick -= one.Weight) <= 0f) { kind = one; break; }
        _anchors ??= MakeAnchors();
        Species s = kind.Species;
        int count = rng.Between(s.GroupMin, s.GroupMax);
        // Its haunts near you, by the kind's own leaning; the open always is.
        var choices = new List<(string Haunt, float W)>();
        foreach (var (haunt, w) in kind.Kind.Haunts)
            if (w > 0f && (haunt == "open" || NearestAnchor(p, haunt, youZone, heading, rng, true) != null)) choices.Add((haunt, w));
        if (choices.Count == 0) choices.Add(("open", 1f));
        float sum = 0f;
        foreach (var c in choices) sum += c.W;
        float roll = rng.Range(0f, sum);
        string where = choices[^1].Haunt;
        foreach (var c in choices)
            if ((roll -= c.W) <= 0f) { where = c.Haunt; break; }
        List<Creature> group = null;
        if (where == "open")
        {
            // Out in the open, ahead of you beyond what you can make out, and on their way somewhere across
            // the way you are going: travellers, a pack out ranging, a clump drifting. You meet on the way.
            // Off to one side ahead, out of your eye's reach, heading for a point on your way: you cross paths.
            if (heading != Vector3.Zero)
                for (int attempt = 0; attempt < 10 && group == null; attempt++)
                {
                    float side = rng.Chance(0.5f) ? 1f : -1f;
                    Vector3 d = attempt < 6 ? heading.Rotated(Vector3.Up, side * rng.Range(1.25f, 1.55f)) : heading.Rotated(Vector3.Up, rng.Range(-0.7f, 0.7f));
                    float r = attempt < 6 ? rng.Range(110f, 170f) * AroundYou / Slice.Game.GameSettings.SpawnOld : rng.Range(p.Sim.Data.Spawning.ViewDistance + 6f, AroundYou - 4f);
                    group = PutAt(p, s, count, you + d * r, 0f, 4f, rng);
                }
            if (group is { Count: > 0 } && heading != Vector3.Zero)
            {
                Vector3 bound = you + heading.Rotated(Vector3.Up, rng.Range(-0.3f, 0.3f)) * rng.Range(60f, 100f);
                if (Open(p, s, bound, 0f)) Toward(group, bound);
            }
            group ??= BringBackGroup(p, s, count, you, rng);
        }
        else if (NearestAnchor(p, where, youZone, heading, rng, false) is { } anchor)
        {
            Vector3 at = p.PatchLocal(_planet.NearestCopy(anchor.At, youZone));
            // Round a living place, outside its streets (the wild keeps out of a town's ground); round a ruin, close in.
            group = where == "road" ? PutAt(p, s, count, at, 0f, 8f, rng)
                : where == "town" ? PutAt(p, s, count, at, anchor.Radius + 40f, anchor.Radius + 75f, rng)
                : PutAt(p, s, count, at, anchor.Radius + 4f, anchor.Radius + 28f, rng);
            if (group != null && where == "road" && anchor.Road != null && group.Count > 0 && group[0].Herd is { } herd)
                _patrols.Add(new Patrol { Herd = herd, Patch = p, Road = anchor.Road, At = anchor.Index, Step = rng.Chance(0.5f) ? 3 : -3 });
        }
        if (group == null || group.Count == 0) return;
        // Out and about now; only those with hours of their own go to rest at theirs.
        if (s.Activity != Activity.Cathemeral) p.Sim.AssignRest(group);
        Keep(group);
        OwnBrought[where] = OwnBrought.GetValueOrDefault(where) + 1;
    }

    sealed class Anchor
    {
        public Vector3 At;
        public float Radius;
        public List<Vector3> Road;
        public int Index;
    }

    /// <summary>A haunt of a kind within reach of a point but not on top of it (zone frame), or null: one ahead of it (its heading) if there is one, by chance.</summary>
    Anchor NearestAnchor(LifePatch p, string haunt, Vector3 youZone, Vector3 heading, Rng rng, bool any)
    {
        float min = p.Sim.Data.Spawning.MinPlayerDistance, max = AroundYou - 5f;
        var found = new List<Anchor>();
        if (haunt is "town" or "ruins")
        {
            foreach (var (at, r) in haunt == "town" ? _anchors.Town : _anchors.Ruins)
            {
                float d = WildSim.Flat(_planet.NearestCopy(at, youZone) - youZone).Length() - r;
                if (d > min * 0.5f && d < max) found.Add(new Anchor { At = at, Radius = r });
            }
        }
        else if (haunt == "road")
        {
            foreach (List<Vector3> road in _anchors.Roads)
                for (int i = 0; i < road.Count; i += 4)
                {
                    float d = WildSim.Flat(_planet.NearestCopy(road[i], youZone) - youZone).Length();
                    if (d > min && d < max) { found.Add(new Anchor { At = road[i], Radius = 0f, Road = road, Index = i }); i += 20; }
                }
        }
        if (found.Count == 0) return null;
        if (any) return found[0];
        // Ahead of you first: what you will walk up to.
        var ahead = found.FindAll(a => heading != Vector3.Zero && heading.Dot(WildSim.Flat(_planet.NearestCopy(a.At, youZone) - youZone).Normalized()) > 0.35f);
        var from = ahead.Count > 0 ? ahead : found;
        return from[rng.Between(0, from.Count - 1)];
    }

    /// <summary>A group put down round you, out of your way and sight, on ground that suits it (the refill's way); the group, or null.</summary>
    List<Creature> BringBackGroup(LifePatch p, Species s, int count, Vector3 you, Rng rng)
    {
        SpawnRules spawning = p.Sim.Data.Spawning;
        float spread = p.Sim.GroupRadius(s, count), edge = p.Half - 30f;
        for (int attempt = 0; attempt < 16; attempt++)
        {
            float a = rng.Range(0f, MathF.Tau), r = rng.Range(spawning.MinPlayerDistance + spread, MathF.Max(spawning.MinPlayerDistance + spread + 20f, AroundYou - spread));
            var at = new Vector3(you.X + MathF.Cos(a) * r, 0f, you.Z + MathF.Sin(a) * r);
            if (MathF.Abs(at.X) > edge || MathF.Abs(at.Z) > edge || !Open(p, s, at, spread) || !Clear(p, at, spread)) continue;
            Vector3 spot = p.Sim.FreeSpot(at, rng);
            if (!s.Flies && p.Sim.Nav.Blocked(spot)) continue;
            List<Creature> group = p.Sim.SpawnGroup(s, spot, count, q => Clear(p, q, 0f) && Open(p, s, q, 0f));
            if (group.Count > 0) return group;
        }
        return null;
    }

    /// <summary>A group sent on its way to a point (patch frame): a herd's or a pack's home moved there, or each one's own.</summary>
    static void Toward(List<Creature> group, Vector3 at)
    {
        if (group[0].Herd is { } herd) { herd.Home = at; herd.Goal = at; herd.GoalTimer = 30f; }
        if (group[0].Pack is { } pack) pack.Home = at;
        foreach (Creature c in group) c.Home = at;
    }

    /// <summary>Each of a patch's patrols' herds, once at its waypoint, is sent on to the next along its road (back the way it came at an end).</summary>
    void StepPatrols(LifePatch patch)
    {
        for (int i = _patrols.Count - 1; i >= 0; i--)
        {
            Patrol p = _patrols[i];
            if (p.Patch != patch) continue;
            if (p.Herd.Members.TrueForAll(m => m.Dead || m.Removed)) { _patrols.RemoveAt(i); continue; }
            Vector3 home = patch.PatchLocal(_planet.NearestCopy(p.Road[p.At], patch.Origin));
            if (WildSim.Flat(p.Herd.Center - home).Length() > 9f)
            {
                // On the way (or turned aside by a fright): its waypoint is still where it is going.
                if (WildSim.Flat(p.Herd.Home - home).Length() > 1f && !p.Herd.Alarmed && p.Herd.Hunting == null)
                {
                    p.Herd.Home = home;
                    p.Herd.Goal = home;
                    p.Herd.GoalTimer = 20f;
                }
                continue;
            }
            int next = p.At + p.Step;
            if (next < 0 || next >= p.Road.Count) { p.Step = -p.Step; next = Math.Clamp(p.At + p.Step, 0, p.Road.Count - 1); }
            p.At = next;
            p.Herd.Home = patch.PatchLocal(_planet.NearestCopy(p.Road[p.At], patch.Origin));
            p.Herd.Goal = p.Herd.Home;
            p.Herd.GoalTimer = 20f;
        }
    }

    /// <summary>New patches took over: the patrols of the patches let go walk on as the new herds, in the patches they came into.</summary>
    void RemapPatrols(Dictionary<Herd, (Herd Herd, LifePatch In)> herds)
    {
        for (int i = _patrols.Count - 1; i >= 0; i--)
        {
            if (_patches.Contains(_patrols[i].Patch)) continue;
            if (herds.TryGetValue(_patrols[i].Herd, out var now)) (_patrols[i].Herd, _patrols[i].Patch) = now;
            else _patrols.RemoveAt(i);
        }
    }
}
