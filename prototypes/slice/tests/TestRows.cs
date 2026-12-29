using System;
using System.Linq;
using GalHack.Claims;
using Godot;
using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using N = System.Numerics;
using S = GalHack.Structures;

namespace Slice.Tests;

/// <summary>A small structure set down by the sleeper for a test: a few iron blocks off a core (or none), and where to aim at one.</summary>
public static class TestRows
{
    /// <summary>A few iron blocks off a core (or none), set down on the ground a few metres off; where there is no ground (space), at the sleeper's chest. <paramref name="turn"/>: the row turned from pointing away (radians), so its blocks stand side by side to the eye rather than behind its core.</summary>
    public static Vessel Row(Game.Game game, Claim claim, bool core, float bearing, out S.Int3[] cells, float off = 3.5f, float turn = 0f, Vector3? exact = null)
    {
        S.Catalogue cat = game.Zone.Data.Catalogue;
        var s = new S.Structure(cat) { Name = $"Sleeper tool test {claim}" };
        S.BlockType bare = cat.Type("iron-plated");
        if (core) S.Building.Place(s, S.Int3.Zero, S.Building.Make(s, cat.CoreType), claim);
        // Three along from the core, and one stood on the first: the end and the top are leaves.
        cells = new[] { new S.Int3(1, 0, 0), new S.Int3(2, 0, 0), new S.Int3(3, 0, 0), new S.Int3(1, 1, 0) };
        foreach (S.Int3 c in cells) s.Set(c, S.Building.Make(s, bare));
        if (!core) s.Set(S.Int3.Zero, S.Building.Make(s, bare));
        s.DirtyChunks.Clear();
        Vector3 feet = game.Survivor.WorldFeet;
        Vector3 spot = Spot(game, bearing, off);
        // Clear of the ground all along it, however the land lies (a few blocks may stand a little off it).
        float top = Rise(game, spot).Top;
        N.Vector3 at = new(spot.X, float.IsNegativeInfinity(top) ? feet.Y + 1f : top + s.Grid.CellSize * 0.5f + 0.3f, spot.Z);
        if (exact is { } place) at = place.ToNumerics();
        float heading = -(bearing + turn); // (a heading turns left, a bearing right)
        Vessel v = core ? Vessel.SpawnBase(game.Zone, s, at, heading) : Vessel.SpawnGroundWreck(game.Zone, s, at, N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, heading));
        float near = s.Blocks().Min(b => (Centre(v, b.pos) - feet) is var d ? new Vector2(d.X, d.Z).Length() : 0f);
        if (exact == null && near < off - 0.1f) throw new InvalidOperationException($"SET-UP MISS: a row set {off} m off on a bearing of {bearing:F2} rad, turned {turn:F2}, has a block {near:F2} m from the sleeper");
        foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        return v;
    }

    /// <summary>Where a row goes: this far off the sleeper's feet on this bearing (radians).</summary>
    static Vector3 Spot(Game.Game game, float bearing, float off) => game.Survivor.WorldFeet + new Vector3(MathF.Cos(bearing), 0f, MathF.Sin(bearing)) * off;

    /// <summary>The ground over the 9 m patch a row stands on: its highest (the row is set clear of it), and how far that is over its lowest.</summary>
    static (float Top, float Spread) Rise(Game.Game game, Vector3 spot)
    {
        float top = float.NegativeInfinity, low = float.PositiveInfinity;
        for (float dx = -4f; dx <= 4f; dx += 1f)
            for (float dz = -4f; dz <= 4f; dz += 1f)
            {
                float h = game.Zone.Grounds.Natural(spot.X + dx, spot.Z + dz);
                (top, low) = (MathF.Max(top, h), MathF.Min(low, h));
            }
        return (top, top - low);
    }

    /// <summary>Of eight bearings round from this one, the one whose patch this far off lies most level (on a slope the row is set clear of its highest ground, metres up over the rest).</summary>
    public static float Levelest(Game.Game game, float bearing, float off) =>
        Enumerable.Range(0, 8).Select(i => bearing + i * MathF.PI / 4f).OrderBy(b => Rise(game, Spot(game, b, off)).Spread).First();

    /// <summary>STAGING: a container of a size stood against a craft's side, clear of everything on it: room in its storage for a test that needs some. Returns where it is anchored.</summary>
    public static S.Int3 Contain(S.Structure s, string type)
    {
        S.BlockType t = s.Catalogue.Type(type);
        S.Int3 by = s.Blocks().Select(b => b.pos).OrderByDescending(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z).First(), at = by + new S.Int3(1, 0, 0) - S.Footprint.Box(t, S.Orientations.Identity).min;
        s.Set(at, S.Building.Make(s, t));
        return at;
    }

    /// <summary>
    /// A design set down as a sleeper's own: its core seated for the Sleepers, as placing one by hand claims it (BuildTool). A design
    /// loaded from a blueprint is nobody's. Passes a failed load (null) through, for the caller's own check.
    /// </summary>
    public static S.Structure Ours(S.Structure design)
    {
        if (design == null) return null;
        S.Int3 core = design.Core ?? throw new InvalidOperationException($"{design.Name} has no core to claim it by");
        design.SetCore(core, design.Get(core), Claim.Sleepers);
        return design;
    }

    /// <summary>
    /// STAGING: a craft with a beam out of it along each way, so many cells from its middle, from the outermost plain block of the highest row with open air all the way out
    /// (<paramref name="low"/>: the lowest); with <paramref name="posts"/>, one at each end down to the hull's own foot.
    /// </summary>
    public static S.Structure Boomed(S.Structure s, bool posts, bool low, params (S.Int3 Way, int Reach)[] booms)
    {
        s.Name += " with booms";
        S.BlockType beam = s.Catalogue.Type("iron-plated");
        int foot = s.Bounds().min.Y + 1;
        foreach (var (way, reach) in booms)
        {
            int Along(S.Int3 p) => p.X * way.X + p.Z * way.Z;
            bool Open(S.Int3 p) { for (S.Int3 q = p + way; Along(q) <= reach; q += way) if (s.Has(q)) return false; return true; }
            S.Int3? root = s.Blocks().Where(b => s.TypeOf(b.block).Function == "" && Along(b.pos) > 0 && Open(b.pos) && S.Building.Check(s, b.pos + way, S.Building.Make(s, beam)) == S.PlaceError.None)
                .OrderByDescending(b => low ? -b.pos.Y : b.pos.Y).ThenByDescending(b => Along(b.pos)).Select(b => (S.Int3?)b.pos).FirstOrDefault();
            if (root is not { } r) throw new InvalidOperationException($"SET-UP MISS: no block of the {s.Name} takes a boom along {way}");
            S.Int3 p = r;
            void Add() { if (S.Building.Place(s, p, S.Building.Make(s, beam), Claim.None) is var e && e != S.PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: no beam at {p}: {e}"); }
            while (Along(p) < reach) { p += way; Add(); }
            while (posts && p.Y > foot) { p += new S.Int3(0, -1, 0); Add(); }
        }
        return s;
    }

    /// <summary>A freeholder's scout of the run's seed that flies on this world's gravity, or on <paramref name="least"/> where that is more (the bay of a ship with its gravity on), a sleeper's own.</summary>
    public static S.Structure Scout(Game.Game game, float least = 0f)
    {
        for (int i = 0, seed = game.World.Seed.GetHashCode() & 0xFFFFFF; i < 120; i++)
            if (S.SmallCraft.Roll(game.Zone.Data.Catalogue, S.CraftRole.Scout, S.CraftStyle.Freeholder, seed + i, MathF.Max(least, game.Zone.Physics.Zone.Strength)) is { } s && S.Building.Refused(s).Count == 0) return Ours(s);
        throw new InvalidOperationException("SET-UP MISS: no scout of 120 rolled flies here");
    }

    public static Vector3 Centre(Vessel v, S.Int3 c) => v.ToWorld(StructureBridge.CellCenter(v.Structure, c));

    /// <summary>A locker block's door, the middle of its front (a metre up), and where to stand to open it, 1.2 m out of its front on the floor.</summary>
    public static Vector3 LockerDoor(Vessel v, S.Int3 anchor) => v.ToWorld(LockerMiddle(v, anchor, out N.Vector3 front) + front * 0.45f);
    public static Vector3 LockerStand(Vessel v, S.Int3 anchor) => v.ToWorld(LockerMiddle(v, anchor, out N.Vector3 front) + front * 1.2f - N.Vector3.UnitY);

    static N.Vector3 LockerMiddle(Vessel v, S.Int3 anchor, out N.Vector3 front)
    {
        v.Structure.TryGet(anchor, out S.Block b);
        front = S.Dirs.Normal(S.Orientations.ToWorld(b.Rot, S.Dir.NegZ));
        return StructureBridge.BlockCenter(v.Structure, anchor, b);
    }

    /// <summary>The block's face toward the eye: where a blast or a look at it lands.</summary>
    public static Vector3 FaceOf(Game.Game game, Vessel v, S.Int3 c)
    {
        Vector3 centre = Centre(v, c), eye = game.Survivor.WorldEye();
        return centre + (eye - centre).Normalized() * v.Structure.Grid.CellSize * 0.45f;
    }
}
