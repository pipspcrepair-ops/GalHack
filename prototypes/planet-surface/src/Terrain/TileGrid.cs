using System;
using Godot;
using Planets.Gen;

namespace PlanetSurface.Terrain;

/// <summary>
/// A wrapping map cut into square tiles: the one bookkeeping every layer that streams the map by tile shares (code-audit #13), the
/// ground's far chunks (<see cref="TerrainStreamer"/>), the roads' tiles (InfraLayer) and the places' city tiles (PoiLayer). A tile's
/// index is canonical, the last tile before a seam as wide as what is left of the map; where a tile is drawn is its copy nearest a
/// point; how far a point is from a tile is measured the short way round the seams. Each layer keeps its own state and jobs per tile.
/// </summary>
public readonly struct TileGrid
{
    /// <summary>The side of the tiles the roads' and the places' layers stream the map by, m.</summary>
    public const float MapTile = 256f;

    /// <summary>A tile's side, and the map's width and height, m.</summary>
    public readonly double Size, Width, Height;

    /// <summary>Tiles across and down the map.</summary>
    public readonly int CountX, CountZ;

    public TileGrid(double size, double width, double height)
    {
        (Size, Width, Height) = (size, width, height);
        CountX = (int)Math.Ceiling(width / size);
        CountZ = (int)Math.Ceiling(height / size);
    }

    /// <summary>A tile index taken round the map onto the canonical one.</summary>
    public (int I, int J) Canonical(int i, int j) => (Mod(i, CountX), Mod(j, CountZ));

    /// <summary>The tile a point (canonical or not) lies in: the point taken round the map first, as the last tile is cut short.</summary>
    public (int I, int J) Of(double x, double z) => ((int)(Mod(x, Width) / Size), (int)(Mod(z, Height) / Size));

    /// <summary>One key for a tile index (canonical), for a layer's dictionary.</summary>
    public static long Key(int i, int j) => (long)i << 32 | (uint)j;

    /// <summary>A tile's extent across and down, m: <see cref="Size"/>, or what is left of the map before its seam.</summary>
    public double SpanX(int i) => Math.Min(Size, Width - i * Size);
    public double SpanZ(int j) => Math.Min(Size, Height - j * Size);

    /// <summary>Where a tile's corner is drawn: its copy nearest a point (frame coordinates).</summary>
    public Vector3 Copy(int i, int j, Vector3 near) => new((float)NearestCopy(i * Size, SpanX(i), near.X, Width), 0f, (float)NearestCopy(j * Size, SpanZ(j), near.Z, Height));

    /// <summary>How far a point is from a tile's nearest edge, m, the short way round the seams (0 inside it).</summary>
    public double Distance(int i, int j, double x, double z)
    {
        var (dx, dz) = Apart(i, j, x, z);
        dx = Math.Max(0, dx);
        dz = Math.Max(0, dz);
        return Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Whether a tile overlaps the square that reaches <paramref name="half"/> each way round a point, the short way round the seams.</summary>
    public bool Overlaps(int i, int j, double x, double z, double half)
    {
        var (dx, dz) = Apart(i, j, x, z);
        return dx <= half && dz <= half;
    }

    /// <summary>How far a point is outside a tile across and down, m (negative inside), the short way round the seams.</summary>
    (double X, double Z) Apart(int i, int j, double x, double z)
    {
        double sx = SpanX(i), sz = SpanZ(j);
        return (Math.Abs(Mathx.WrapDelta(i * Size + sx * 0.5 - x, Width)) - sx * 0.5, Math.Abs(Mathx.WrapDelta(j * Size + sz * 0.5 - z, Height)) - sz * 0.5);
    }

    /// <summary>The copy of a span starting at <paramref name="canonical"/>, <paramref name="size"/> long, whose middle is nearest <paramref name="focus"/> on a map <paramref name="period"/> round.</summary>
    public static double NearestCopy(double canonical, double size, double focus, double period) =>
        canonical + period * Math.Round((focus - canonical - size * 0.5) / period);

    public static int Mod(int v, int m) => (v % m + m) % m;

    public static double Mod(double v, double m)
    {
        v %= m;
        return v < 0 ? v + m : v;
    }
}
