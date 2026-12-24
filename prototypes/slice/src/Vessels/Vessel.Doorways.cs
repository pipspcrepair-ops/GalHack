using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Places;
using Slice.Surface;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// The ground before a base's doors (T4.5, the owner, 25 Dec). Where the earth stands more than half a metre over the foot of a door that leads outside (less than that can't go: the ground is dug by
/// the metre), it is cleared before it: the door's width and a metre to each side, level for three metres past the base's last block, then up a slope anybody walks to the edge of the open ground. Never the ground that carries something else: the
/// clearing stops short of it. Nothing is ever put before a door that hangs over lower ground. Worked out from the base and the world each time, so nothing of it is kept.
/// </summary>
public partial class Vessel
{
    /// <summary>How far past the base's last block the way out of a door is level, how much wider than the door it is on each side, and how far from there it goes on up at the most, m.</summary>
    const float LevelOut = 3f, Aside = 1f, SlopeOut = 12f;

    /// <summary>Half a ground cell, m: one goes by its middle.</summary>
    const float HalfCell = 0.5f;

    /// <summary>What there is to clear before each of its doors that needs it, a door's own together.</summary>
    internal IEnumerable<List<TerrainDigging.Terrain.StructureVolume>> BeforeDoors()
    {
        if (!Zone.HasGround || N.Vector3.Transform(N.Vector3.UnitY, Body.Rotation).Y < 0.999999f) yield break;
        Carried carried = null;
        foreach (var (at, door) in Structure.Blocks().Where(b => Structure.TypeOf(b.block).IsDoor).ToList())
            foreach (Dir face in new[] { Dir.PosZ, Dir.NegZ })
                if (Orientations.ToWorld(door.Rot, face).Vec() is { Y: 0 } way && Before(Structure.CellsOf(at, door).ToList(), way, ref carried) is { Count: > 0 } parts) yield return parts;
    }

    /// <summary>What there is to clear on one side of a door: nothing where no way leads straight out on it, or no earth stands in it.</summary>
    List<TerrainDigging.Terrain.StructureVolume> Before(List<Int3> door, Int3 way, ref Carried carried)
    {
        float cell = Structure.Grid.CellSize;
        var across = new Int3(way.Z, 0, way.X);
        int foot = door.Min(c => c.Y), high = door.Max(c => c.Y), aside = Math.Max(1, (int)MathF.Round(Aside / cell));
        var own = door.Where(c => c.Y == foot).ToHashSet();
        Int3 first = own.MinBy(c => Int3.Dot(c, across));
        int wide = own.Count;
        var (min, max) = Structure.Bounds();
        bool Stops(Int3 c) => Structure.TryGet(c, out Block b) && Structure.TypeOf(b) is var t && (t.IsDoor || t.Collide != Collide.None);
        // Its own way out, each column of it till a block stands in it: the base's last block under or over it is where outside begins.
        bool Open(Int3 c) => Enumerable.Range(foot, Math.Min(high - foot + 1, 2)).All(y => !Stops(new Int3(c.X, y, c.Z)));
        var going = own.ToHashSet();
        int last = 0;
        for (int k = 1; ; k++)
        {
            going.RemoveWhere(c => !Open(c + way * k));
            if (going.Count == 0) return null; // (it leads into a room, or on to another door)
            Int3 row = first + way * k;
            if (row.X < min.X || row.X > max.X || row.Z < min.Z || row.Z > max.Z) break;
            if (going.Any(c => Enumerable.Range(min.Y, max.Y - min.Y + 1).Any(y => Structure.Has(new Int3(c.X + way.X * k, y, c.Z + way.Z * k))))) last = k;
        }
        float sill = Body.ToParent(StructureBridge.CellCenter(Structure, first)).Y - cell * 0.5f;
        N.Vector3 Over(Int3 c) => Body.ToParent(StructureBridge.CellCenter(Structure, c));
        float Ground(Int3 c) => Over(c) is var p ? Zone.Grounds.Natural(p.X, p.Z) : 0f;
        int level = last + (int)MathF.Ceiling(LevelOut / cell), most = level + (int)(SlopeOut / cell);
        if (!Enumerable.Range(1, level).Any(k => going.Any(c => Ground(c + way * k) > sill + HalfCell))) return null;

        // The way out goes by the ground's own cells, a metre each: level with the one its foot is in, then a cell up for each metre on, till no more of a cell is over that: what is left is a bank
        // of half a metre to one and a half, a jump at the most.
        var floors = Enumerable.Repeat(MathF.Floor(sill + 0.2f), level).ToList();
        float on = 0f;
        for (int k = level + 1; k <= most && going.Max(c => Ground(c + way * k)) - floors[^1] > 1f + HalfCell; k++)
            floors.Add(floors[^1] + ((on = on > 0.99f ? cell : on + cell) > 0.99f ? 1f : 0f));

        carried ??= new Carried(this);
        var parts = new List<TerrainDigging.Terrain.StructureVolume>();
        var columns = Enumerable.Range(-aside, wide + 2 * aside).Select(i => first + across * i).ToList();
        for (int k = 1; k <= floors.Count; k++)
        {
            float floor = floors[k - 1];
            foreach (Int3 c in columns.ToList())
            {
                Int3 at = c + way * k;
                N.Vector3 p = Over(at);
                float ground = Zone.Grounds.Natural(p.X, p.Z), from = floor, to = ground + 1f;
                if (carried.Under(p) is { } under)
                {
                    // Something stands there: on the ground as it lies, and all of it stays; or down in what was cleared, and only what is under it does.
                    if (under >= ground)
                    {
                        columns.Remove(c);
                        going.Remove(c);
                        continue;
                    }
                    from = MathF.Max(from, under);
                }
                // Up to the first block of its own over it: the earth on a roof stays.
                int over = Enumerable.Range(foot, Math.Max(0, max.Y - foot + 1)).FirstOrDefault(y => Structure.Has(new Int3(at.X, y, at.Z)), int.MaxValue);
                if (over != int.MaxValue) to = MathF.Min(to, sill + (over - foot) * cell);
                if (to - from < 0.1f) continue;
                // (A hair wider than its cell, so a ground cell between two of its cells is one's or the other's, and one on its edge goes whichever way the base is turned.)
                parts.Add(new(new N.Vector3(p.X, (from + to) * 0.5f, p.Z), Body.Rotation, new N.Vector3(cell + Hair, to - from, cell + Hair)));
            }
            if (going.Count == 0) break;
        }
        return parts;
    }

    /// <summary>What stands on the ground round a base that isn't its own: other structures, devices, bikes, and of the world's own a place, a road, what stands by one, a bridge.</summary>
    sealed class Carried
    {
        readonly LandingGround _world;
        /// <summary>The columns of what stands there: each one's middle, half its width, and the height the ground has to stay up to under it.</summary>
        readonly List<(N.Vector3 At, float Half, float Up)> _there = new();

        public Carried(Vessel self)
        {
            SurfaceZone zone = self.Zone;
            float Reach(Vessel v) => v.Structure.Bounds() is var (lo, hi) ? new N.Vector3(hi.X - lo.X + 1, hi.Y - lo.Y + 1, hi.Z - lo.Z + 1).Length() * v.Structure.Grid.CellSize : 0f;
            float reach = Reach(self) + LevelOut + SlopeOut;
            _world = new LandingGround(zone.Planet, zone.Infra, new(), self.Body.Position, reach, 0f);
            foreach (Vessel v in zone.Vessels.Where(v => v != self && (v.Body.Position - self.Body.Position).Length() < reach + Reach(v)))
            {
                float half = v.Structure.Grid.CellSize * 0.5f;
                var foot = v.Structure.Cells().Select(c => v.Body.ToParent(StructureBridge.CellCenter(v.Structure, c.pos))).GroupBy(p => ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)))
                    .Select(g => g.MinBy(p => p.Y)).ToList();
                float hull = foot.Min(p => p.Y) - half, low = v.Spec is { Legs.Length: > 0 } ? v.Body.Position.Y + SkyTraffic.Lowest(v) : hull;
                // (Its feet out from under it stand on ground of their own.)
                if (v.Spec != null) foot.AddRange(v.Spec.Legs.Select(l => v.Body.ToParent(l.Hip)));
                Stands(zone, foot, half, low, hull);
            }
            foreach (Device d in zone.Devices.Where(d => d.HeldBy == null)) Stands(zone, new() { d.At.Origin.ToNumerics() }, 0.6f, d.At.Origin.Y, d.At.Origin.Y);
            foreach (var b in zone.Bikes.All) Stands(zone, new() { b.Position.ToNumerics() }, 1f, b.Position.Y - 1f, b.Position.Y - 1f);
        }

        /// <summary>
        /// Something standing on the ground: all of the ground there stays. Or most of it is well under the ground as the world made it, down in what has been cleared, and only what is under it
        /// stays. Nothing for what is flying over.
        /// </summary>
        void Stands(SurfaceZone zone, List<N.Vector3> foot, float half, float low, float hull)
        {
            var over = foot.Select(p => zone.Grounds.Natural(p.X, p.Z)).OrderBy(g => g).ToList();
            if (low > over[^1] + 1.5f) return;
            float up = over[over.Count / 2] - hull > 1.2f ? low : float.MaxValue;
            _there.AddRange(foot.Select(p => (p, half, up)));
        }

        /// <summary>The height the ground a metre square round a point has to stay up to for what stands within a metre of it: over the ground itself where all of it has to; null where nothing stands.</summary>
        public float? Under(N.Vector3 p)
        {
            if (_world.Carries(p, 1f)) return float.MaxValue;
            float? up = null;
            foreach (var (at, half, high) in _there)
                if (MathF.Max(MathF.Abs(at.X - p.X), MathF.Abs(at.Z - p.Z)) < half + 1.5f && !(up >= high)) up = high;
            return up;
        }
    }
}
