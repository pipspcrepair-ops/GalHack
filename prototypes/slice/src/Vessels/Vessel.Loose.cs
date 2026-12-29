using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using Slice.Surface;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>A loose vessel's real shape, as the world sees it: the corners of what collides.</summary>
public sealed partial class Vessel
{
    /// <summary>What its body collides with, chunk by chunk: the very shapes the engine was given, or is about to be (<see cref="Collides"/>).</summary>
    readonly Dictionary<ChunkKey, ChunkColliders> _hull = new();

    /// <summary>Their corners, structure frame, each once; null when a chunk has changed since.</summary>
    N.Vector3[] _corners;

    /// <summary>Some chunks' collision, as made for its body, noted as what it now collides with.</summary>
    List<ChunkColliders> Collides(List<ChunkColliders> chunks)
    {
        foreach (ChunkColliders c in chunks)
            if (c.IsEmpty) _hull.Remove(c.Chunk);
            else _hull[c.Chunk] = c;
        _corners = null;
        return chunks;
    }

    N.Vector3[] Corners => _corners ??= StructureBridge.Corners(_hull.Values).Distinct().ToArray(); // (neighbours share theirs)

    /// <summary>The corners, in the world, of what the body collides with.</summary>
    public IEnumerable<Vector3> ShapeCorners() => Corners.Select(ToWorld);

    /// <summary>Loose, the wind meets the box round all it collides with, as it lies (<see cref="Body.WindArea"/>).</summary>
    void MeetWind() => Body.DragBox = Corners.Length == 0 ? N.Vector3.Zero : Corners.Aggregate(N.Vector3.Max) - Corners.Aggregate(N.Vector3.Min);

    /// <summary>The plants and boulders its own blocks lie in, being looked up by a worker, and which of the ground round it was solid as it came to rest.</summary>
    TickJob<List<(long Plant, N.Vector3 Root, float Top)>> _among;
    Func<Vector3, bool> _met;

    /// <summary>The box round it where it last lay: on solid ground, or as that was last asked.</summary>
    Region? _lay;

    /// <summary>Ticks from the asking to the felling: what the worker takes for the biggest hulk, with room for a loaded machine.</summary>
    const int AmongLead = 60;

    /// <summary>
    /// Those of them still to be felled, and how many go in a tick, of one far chunk (each is read as its first one goes): where somebody has come up meanwhile, each costs the ground's own collision.
    /// </summary>
    Queue<(long Plant, N.Vector3 Root)> _toFell;
    const int FelledATick = 4;

    /// <summary>How far a plant may be in it and only lean on it, m.</summary>
    const float Leans = 0.05f;

    /// <summary>Whether those are still to be felled.</summary>
    internal bool AmongPlants => _among != null || _toFell != null;

    /// <summary>Whether it lay there already when it was last asked, as it does now.</summary>
    internal bool LayHere(Region round) => _lay is { } lay && Same(lay, round);

    /// <summary>It lies there on ground that is solid: whatever stands there, the engine has it out of.</summary>
    internal void Lies(Region round) => _lay = round;

    /// <summary>
    /// It lies at rest where nothing is solid, plants no more than the ground: anywhere but where it last lay, it came down through whatever grows there. The plants and boulders its own blocks are
    /// in are looked up, once, and felled (<see cref="FellAmong"/>). Left standing they turned solid inside it when somebody came, threw it metres up and shook it for good.
    /// Those on solid ground are the engine's: a wreck comes to rest against them, and a hull the rules put down breaks them (HullBinding.BreakTrees).
    /// </summary>
    internal void LiesAmong(Region round)
    {
        if (LayHere(round)) return;
        _lay = round;
        var parts = new List<(Vector3 Lo, Vector3 Hi)>();
        N.Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        void Part(N.Vector3 min, N.Vector3 max)
        {
            (lo, hi) = (N.Vector3.Min(lo, min), N.Vector3.Max(hi, max));
            N.Vector3 middle = (min + max) * 0.5f, half = N.Vector3.Max((max - min) * 0.5f - new N.Vector3(Leans), N.Vector3.Zero);
            parts.Add(((middle - half).ToGodot(), (middle + half).ToGodot()));
        }
        foreach (ChunkColliders c in _hull.Values)
        {
            foreach (BoxCollider box in c.Boxes) Part(box.Center - box.Size * 0.5f, box.Center + box.Size * 0.5f);
            foreach (HullCollider hull in c.Hulls) Part(hull.Points.Aggregate(N.Vector3.Min), hull.Points.Aggregate(N.Vector3.Max));
        }
        if (parts.Count == 0) return;
        _met = Zone.Streamer.Collided(round.Min.ToGodot(), round.Max.ToGodot());
        _among = new(Zone.Scatter.InLater(GodotMath.WorldTransformOf(Body), lo.ToGodot(), hi.ToGodot(), parts), Zone.Tick + AmongLead, "the plants a wreck lies in");
    }

    /// <summary>
    /// Those are felled from the tick they are due, or as soon after as the worker is done (<see cref="TickJob{T}.There"/>), a few a tick; not those on ground that was solid: the engine has met them,
    /// and it may be leaning on one. Moved since, it is asked again where it comes to rest.
    /// </summary>
    internal void FellAmong(Region round)
    {
        if (!AmongPlants) return;
        if (!LayHere(round))
        {
            (_among, _met, _toFell) = (null, null, null);
            return;
        }
        if (_among is { } asked)
        {
            if (!asked.There(Zone.Tick)) return;
            _toFell = new(Zone.Scatter.Standing(asked.Task).Where(p => !_met(p.Root.ToGodot())).Select(p => (p.Plant, p.Root)).OrderBy(p => FarBuilder.ChunkOfScatter(p.Plant)));
            (_among, _met) = (null, null);
        }
        if (_toFell.TryPeek(out var first) && Zone.ReadTrees(first.Root.ToGodot())) return; // (its far chunk's, read for the first time: enough for a tick)
        var now = new List<(long Plant, N.Vector3 Root)>();
        while (now.Count < FelledATick && _toFell.TryPeek(out var plant) && (now.Count == 0 || FarBuilder.ChunkOfScatter(plant.Plant) == FarBuilder.ChunkOfScatter(now[0].Plant))) now.Add(_toFell.Dequeue());
        Zone.Uproot(now);
        if (_toFell.Count == 0) _toFell = null;
    }

    static bool Same(Region a, Region b) => (a.Min - b.Min).Length() < Leans && (a.Max - b.Max).Length() < Leans;

    /// <summary>
    /// How far the deepest corner of the shape is below the ground at or under it, m (negative: it is all above). Lets a loose body
    /// be set down on ground that has no collision to land on. The ground is walked only under corners it can reach (<see cref="Ground.Over"/>), the likeliest first, till none left can be deeper:
    /// a big hull has tens of thousands, and all but a few are over others.
    /// </summary>
    public float DepthBelow()
    {
        int none = 0;
        return DepthBelow(float.PositiveInfinity, ref none);
    }

    /// <summary>The same for one that may be far over it yet.</summary>
    /// <param name="within">All of it further over the ground than this, m, it isn't told how far: the lowest number there is.</param>
    /// <param name="ahead">
    /// How many squares of the map nobody has read (<see cref="Ground.Bound"/>) may be read before they are needed, one taken off for each that is. The answer never turns on how many were: near enough
    /// for any of them to matter, all that are missing are read there and then.
    /// </param>
    /// <param name="unsolid">Only of its corners over land that has no collision (<see cref="PlanetSurface.Terrain.TerrainStreamer.CollidesAt"/>): the engine holds up the rest.</param>
    public float DepthBelow(float within, ref int ahead, bool unsolid = false)
    {
        N.Vector3[] corners = Corners;
        if (corners.Length == 0 || Zone.Grounds.Of(Body.WorldPosition.ToGodot()) is not { } ground) return float.MinValue;
        if (_at.Length < corners.Length) (_at, _in) = (new N.Vector3[corners.Length], new int[corners.Length]);
        N.Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int i = 0; i < corners.Length; i++)
        {
            N.Vector3 p = _at[i] = Body.WorldPoint(corners[i]);
            (lo, hi) = (N.Vector3.Min(lo, p), N.Vector3.Max(hi, p));
        }
        Ground.Bound high = _under = ground.Over(lo.X, lo.Z, hi.X, hi.Z, _under);
        // How low it comes over each square.
        Span<float> lowest = high.Squares <= 1024 ? stackalloc float[high.Squares] : new float[high.Squares];
        lowest.Fill(float.PositiveInfinity);
        for (int i = 0; i < corners.Length; i++)
        {
            int square = _in[i] = high.Square(_at[i].X, _at[i].Z);
            lowest[square] = MathF.Min(lowest[square], _at[i].Y);
        }
        int unread = -1;
        for (int i = 0; i < lowest.Length && unread < 0; i++)
            if (lowest[i] < float.PositiveInfinity && !high.Read(i)) unread = i;
        if (unread >= 0 && lo.Y - ground.Rough(lo.X, lo.Z, hi.X, hi.Z) > within)
        {
            for (; unread < lowest.Length && ahead > 0; unread++)
                if (lowest[unread] < float.PositiveInfinity && !high.Read(unread)) (_, ahead) = (high.Most(unread), ahead - 1);
            return float.MinValue;
        }
        // From here on, how low a corner over each has to be for the land to reach it.
        bool any = false;
        for (int i = 0; i < lowest.Length; i++)
        {
            float reach = lowest[i] < float.PositiveInfinity ? high.Most(i) + within : float.NegativeInfinity;
            any |= lowest[i] <= reach;
            lowest[i] = reach;
        }
        _may.Clear();
        if (any)
            for (int i = 0; i < corners.Length; i++)
                if (_at[i].Y <= lowest[_in[i]] && high.At(_at[i].X, _at[i].Z) - _at[i].Y is var may && may >= -within && !(unsolid && Zone.Streamer.CollidesAt(_at[i].ToGodot()))) _may.Add((may, i));
        _may.Sort(static (a, b) => b.Depth.CompareTo(a.Depth));
        float deepest = float.MinValue;
        foreach (var (may, i) in _may)
        {
            if (may <= deepest) break;
            deepest = MathF.Max(deepest, ground.Top(_at[i].X, _at[i].Z, _at[i].Y) - _at[i].Y);
        }
        return deepest;
    }

    /// <summary>The land it falls over or lies on, as far as it has been read: nobody else keeps it far from everybody, and a big hull's takes a tenth of a second to read again.</summary>
    Ground.Bound _under;

    /// <summary>It is where the ground is solid: it asks no more.</summary>
    public void ForgetLand() => _under = default;

    // (The world's own thread's alone: where each corner is, over which square, and how deep it can be at the most.)
    static N.Vector3[] _at = Array.Empty<N.Vector3>();
    static int[] _in = Array.Empty<int>();
    static readonly List<(float Depth, int Corner)> _may = new();
}
