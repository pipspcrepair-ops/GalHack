using System;
using System.Collections.Generic;
using Godot;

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

    const int TileBits = 4, Tile = 1 << TileBits, MostTiles = 2048;
    readonly Dictionary<long, float[]> _land = new();
    float[] _landTile;
    long _landKey = long.MinValue;

    /// <summary>
    /// The undug land's height at a metre's corner, kept once worked out (a height costs microseconds, and a turret on its target looks along
    /// nearly the same line every tick). The land doesn't change under it: what is dug has its collision streamed, where this isn't asked.
    /// </summary>
    float Corner(int x, int z)
    {
        long key = ((long)(x >> TileBits) << 32) ^ (uint)(z >> TileBits);
        if (key != _landKey)
        {
            if (!_land.TryGetValue(key, out _landTile))
            {
                if (_land.Count >= MostTiles) _land.Clear();
                _land[key] = _landTile = new float[Tile * Tile];
                Array.Fill(_landTile, float.NaN);
            }
            _landKey = key;
        }
        ref float h = ref _landTile[((x & (Tile - 1)) << TileBits) | (z & (Tile - 1))];
        if (!float.IsNaN(h)) return h;
        ColumnsRead++;
        float land = Zone.Grounds.Natural(x, z);
        return float.IsFinite(land) ? h = land : land; // (no ground there: asked again, a body may come)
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
    /// collision has had its say); false if it doesn't. Its start is over the land.
    /// </summary>
    bool IntoLand(Vector3 a, Vector3 dir, float len, float overStart, float overEnd, out float at)
    {
        at = 0f;
        float before = 0f, over = overStart;
        ColumnsRead = 0;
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
            if (over <= 0f)
            {
                float clear = before, inside = next;
                while (inside - clear > Face)
                {
                    float mid = (clear + inside) * 0.5f;
                    Vector3 m = a + dir * mid;
                    if (m.Y > LandAt(m)) clear = mid; else inside = mid;
                }
                at = (clear + inside) * 0.5f;
                return true;
            }
            before = next;
        }
        return false;
    }
}
