using System;
using System.Collections.Generic;
using GalHack.Arms;
using Godot;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Arms;

/// <summary>
/// Where a line meets the land past its streamed collision (T7.55, "A long look goes through a hill"): the height map walked along the line.
/// Its two ends alone, asked before, let a look pass through whatever stood between them: a turret fired at what a rise hid from it.
/// </summary>
public partial class ArmsHost
{
    /// <summary>A line no longer than this is asked at its two ends alone, m: a round's way in a tick, which its next tick goes on from.</summary>
    const float TwoEnds = 16f;

    /// <summary>The least step along the line, m, and the share of how far it has come that a step may be: what is stepped over that far off is under half a degree of the view.</summary>
    const float LeastStep = 1f, StepOfWay = 0.0075f;

    /// <summary>A step's share of the line's height over the land there: a ridge stepped over would have to rise eight times as fast as it runs, on both its sides.</summary>
    const float StepOfHeight = 0.25f;

    /// <summary>How near the step that went into the land is halved to where it did, m.</summary>
    const float Face = 0.05f;

    /// <summary>Columns of the height map worked out for the last line, for what it costs (tests): the ones no line had asked for before.</summary>
    public int ColumnsRead { get; private set; }

    /// <summary>
    /// How many heights no line had asked for before all the turrets' looks in this world may work out together in a tick (a few microseconds
    /// each). What is stored costs next to nothing, so a line once known is answered however little is left; a new one is known in a tick or a few.
    /// </summary>
    public const int HeightsATick = 512;

    int _left;
    ulong _tick;
    bool _sparing, _unknown; // (a look within what is left; one that ran out)

    /// <summary>What a turret's look along a line meets first (<see cref="Sweep(N.Vector3, N.Vector3, object, ulong, float, out ShotHit)"/>), within <see cref="HeightsATick"/>. Null: not known yet, to be asked again next tick.</summary>
    public bool? Look(N.Vector3 from, N.Vector3 to, object ignore, out ShotHit hit)
    {
        Spare();
        bool met = Sweep(from, to, ignore, 0, 0f, out hit);
        return Known(met);
    }

    /// <summary>The same of <see cref="Stops"/>.</summary>
    public bool? LookStops(Vector3 from, Vector3 dir, float len, Vessel own, out ShotHit hit)
    {
        Spare();
        bool met = Stops(from, dir, len, own, out hit);
        return Known(met);
    }

    void Spare()
    {
        ulong tick = Engine.GetPhysicsFrames();
        if (tick != _tick) (_tick, _left) = (tick, HeightsATick);
        (_sparing, _unknown) = (true, false);
    }

    bool? Known(bool met)
    {
        _sparing = false;
        return _unknown ? null : met;
    }

    // Tiles of land, in two halves: where the newer is full the older is dropped, and a tile asked for again goes back into the newer. So what
    // lines are using stays (emptied all at once, every turret's line was to be worked out again in one tick).
    const int TileBits = 4, Tile = 1 << TileBits, HalfTiles = 4096;
    Dictionary<long, float[]> _land = new(), _landBefore = new();
    float[] _landTile;
    long _landKey = long.MinValue;

    /// <summary>
    /// The undug land's height at a metre's corner, kept once worked out (a height costs microseconds, and a turret on its target looks along
    /// nearly the same line every tick); no number where a look may work out no more this tick. The land doesn't change under it: what is dug has its collision streamed, where this isn't asked.
    /// </summary>
    float Corner(int x, int z)
    {
        long key = ((long)(x >> TileBits) << 32) ^ (uint)(z >> TileBits);
        if (key != _landKey)
        {
            if (!_land.TryGetValue(key, out _landTile))
            {
                if (_land.Count >= HalfTiles)
                {
                    (_land, _landBefore) = (_landBefore, _land);
                    _land.Clear();
                }
                if (!_landBefore.Remove(key, out _landTile))
                {
                    _landTile = new float[Tile * Tile];
                    Array.Fill(_landTile, float.NaN);
                }
                _land[key] = _landTile;
            }
            _landKey = key;
        }
        ref float h = ref _landTile[((x & (Tile - 1)) << TileBits) | (z & (Tile - 1))];
        if (!float.IsNaN(h)) return h;
        if (_sparing && _left <= 0) { _unknown = true; return h; }
        float land = Zone.Grounds.Natural(x, z);
        if (!float.IsFinite(land)) return land; // (no ground there: asked again, a body may come)
        if (_sparing) _left--;
        ColumnsRead++;
        return h = land;
    }

    /// <summary>Over the nearest corner by more than this, m, a line isn't yet at the land between them.</summary>
    const float WellOver = 4f;

    /// <summary>The land's height between its metres' corners, as the ground's own metre-wide faces lie.</summary>
    float LandAt(Vector3 p)
    {
        int x = Mathf.FloorToInt(p.X), z = Mathf.FloorToInt(p.Z);
        float u = p.X - x, w = p.Z - z;
        return Mathf.Lerp(Mathf.Lerp(Corner(x, z), Corner(x + 1, z), u), Mathf.Lerp(Corner(x, z + 1), Corner(x + 1, z + 1), u), w);
    }

    /// <summary>
    /// How far along a line (zone frame, unit direction) it goes into the undug land where that has no collision streamed (where it has, the
    /// collision has had its say); false if it doesn't, or if a look ran out of heights on its way. Its start is over the land.
    /// </summary>
    bool IntoLand(Vector3 a, Vector3 dir, float len, float overStart, float overEnd, out float at)
    {
        at = 0f;
        float before = 0f, over = overStart;
        while (before < len)
        {
            float step = MathF.Max(over * StepOfHeight, MathF.Max(LeastStep, before * StepOfWay));
            float next = MathF.Min(len, before + step);
            Vector3 p = a + dir * next;
            if (next < len && Zone.Streamer.CollidesAt(p)) { (before, over) = (next, LeastStep); continue; } // (its height isn't asked for: the shortest steps till it is)
            if (next >= len) over = overEnd;
            else
            {
                over = p.Y - Corner(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Z));
                if (over < WellOver) over = p.Y - LandAt(p);
            }
            if (_unknown) return false;
            if (over <= 0f)
            {
                float clear = before, inside = next;
                while (inside - clear > Face)
                {
                    float mid = (clear + inside) * 0.5f;
                    Vector3 m = a + dir * mid;
                    if (m.Y > LandAt(m)) clear = mid; else inside = mid;
                }
                if (_unknown) return false;
                at = (clear + inside) * 0.5f;
                return true;
            }
            before = next;
        }
        return false;
    }
}
