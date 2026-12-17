using System;

namespace GalHack.Terrain;

/// <summary>
/// A level pad for something built on the ground, usually a point of interest. Inside the
/// footprint and a flat apron around it the ground is exactly at <see cref="PadY"/>: higher
/// ground is cut away, lower ground is filled, so the building's floor rests on solid ground at
/// every corner and its doors open onto level ground. Beyond the apron the pad blends back into
/// the natural terrain over <see cref="Blend"/> metres, wide enough that the cut and fill slopes
/// stay climbable. Cells listed in the carve mask (rooms a mine or a buried lab digs below the
/// pad) are kept open.
///
/// A stamp is part of the seeded terrain, not a player edit: it is a pure function of the planet
/// seed, so every machine generates the same pad, and digging rules still apply on top of it.
/// Coordinates are world cells on the torus; distances wrap across both seams.
/// </summary>
/// <summary>What the ground of a stamped place is made of: its own land, or a made surface laid on it. Lawn: levelled, and the land's own ground left showing (a garden, a park).</summary>
public enum StampSurface : byte { Natural, Concrete, Tarmac, Gravel, Dirt, Lawn }

/// <summary>What a stamp does to the ground: see <see cref="TerrainStamp.Shape"/>.</summary>
public enum StampShape : byte { Pad, Bowl, Terraces, Cut, Tilt, Furrow, Road, Buried, Pit }

/// <summary>What a stretch of a road stamp does: lies on the ground (cut and filled to its deck), crosses on a bridge (the ground is left alone), or runs in a tunnel (the ground is left alone and a bore is kept open).</summary>
public enum RoadSpan : byte { Ground, Bridge, Tunnel }

public sealed class TerrainStamp
{
    public readonly string Name;

    /// <summary>Footprint in world cells, min inclusive, max exclusive (canonical: inside the map).</summary>
    public readonly int MinX, MinZ, MaxX, MaxZ;

    /// <summary>World y of the pad surface: cells below it are ground, cells from it up are open.</summary>
    public readonly int PadY;

    public readonly float Apron, Blend;

    readonly double _width, _height, _cx, _cz, _halfX, _halfZ;
    readonly int _carveX, _carveY, _carveZ, _carveW, _carveH, _carveD;
    readonly bool[] _carve;

    /// <summary>
    /// Same box as the carve: cells left solid inside a building's outer walls. The ground runs into them,
    /// but only just (<see cref="WallDensity"/>), so its surface stays inside the wall, behind the room's own face.
    /// </summary>
    public bool[] Walls { get; init; }

    /// <summary>The most a wall cell's density reaches: the surface toward an opened room lies well inside the wall, at any depth.</summary>
    public const float WallDensity = 0.05f;

    /// <summary>
    /// The share of it a wall cell keeps in the course the ground runs through. The ground height is the
    /// crossing between a cell and the one over it, so a wall cell held to the depth above pulls the surface
    /// down inside the wall, and with it the last vertex out at the wall's face: a curved dip along every
    /// wall. Near its true value the surface runs level into the wall; a little under it, it stays clear of
    /// the top of a sill on level ground (four centimetres down, not coplanar), and follows a slope.
    /// </summary>
    public const float WallTop = 0.85f;

    /// <summary>What ground of this true density may be in a wall cell.</summary>
    public static float InWall(float density) => density <= 0f ? density : density <= 1f ? density * WallTop : MathF.Min(density, WallDensity);

    public TerrainStamp(string name, int minX, int minZ, int maxX, int maxZ, int padY, float apron, float blend,
        double planetWidth, double planetHeight, int carveX = 0, int carveY = 0, int carveZ = 0, int carveW = 0, int carveH = 0, int carveD = 0, bool[] carve = null)
    {
        Name = name;
        MinX = minX;
        MinZ = minZ;
        MaxX = maxX;
        MaxZ = maxZ;
        PadY = padY;
        Apron = apron;
        Blend = blend;
        _width = planetWidth;
        _height = planetHeight;
        _cx = (minX + maxX) * 0.5;
        _cz = (minZ + maxZ) * 0.5;
        _halfX = (maxX - minX) * 0.5;
        _halfZ = (maxZ - minZ) * 0.5;
        _carveX = carveX;
        _carveY = carveY;
        _carveZ = carveZ;
        _carveW = carveW;
        _carveH = carveH;
        _carveD = carveD;
        _carve = carve;
    }

    /// <summary>The middle of the footprint in world metres (x, z; canonical unless the stamp straddles a seam).</summary>
    public double CenterX => _cx;
    public double CenterZ => _cz;

    /// <summary>Half-size of the area the stamp can change, metres from its centre on each axis.</summary>
    public double ReachX => Math.Max(_halfX + Apron + Blend, ShapeReach);
    public double ReachZ => Math.Max(_halfZ + Apron + Blend, ShapeReach);

    /// <summary>Signed offsets from the footprint centre, taking the short way round both seams.</summary>
    public void Offset(double x, double z, out double dx, out double dz)
    {
        dx = Wrap(x - _cx, _width);
        dz = Wrap(z - _cz, _height);
    }

    /// <summary>How much of the pad applies at a point: 1 on the footprint and apron, easing to 0 at the blend's edge.</summary>
    public float Weight(double x, double z)
    {
        if (Shape == StampShape.Road) return RoadWeight(x, z);
        if (Shape == StampShape.Buried) return OverCarve(x, z) || Raises(x, z) ? 0.01f : 0f;
        Offset(x, z, out double dx, out double dz);
        double ox = Math.Max(0, Math.Abs(dx) - _halfX), oz = Math.Max(0, Math.Abs(dz) - _halfZ);
        if (ox > Apron + Blend || oz > Apron + Blend) return 0f;
        float d = (float)Math.Sqrt(ox * ox + oz * oz);
        if (d <= Apron) return 1f;
        float t = Math.Clamp((d - Apron) / Blend, 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }

    /// <summary>Whether a footprint cell (world x, z) lies on the stamp's footprint itself.</summary>
    public bool OnFootprint(double x, double z)
    {
        Offset(x + 0.5, z + 0.5, out double dx, out double dz);
        return Math.Abs(dx) < _halfX && Math.Abs(dz) < _halfZ;
    }

    /// <summary>Whether a cell must stay open: part of a room the building digs below its pad.</summary>
    public bool IsCarved(int x, int y, int z)
    {
        if (Shape == StampShape.Road) return InBore(x + 0.5, y + 0.5, z + 0.5);
        if (_carve == null) return false;
        int ly = y - _carveY;
        if ((uint)ly >= (uint)_carveH) return false;
        // Local x and z the short way round the seams, from the carve box's corner.
        int lx = (int)Math.Floor(Wrap(x - _carveX + 0.5 - _carveW * 0.5, _width) + _carveW * 0.5);
        int lz = (int)Math.Floor(Wrap(z - _carveZ + 0.5 - _carveD * 0.5, _height) + _carveD * 0.5);
        if ((uint)lx >= (uint)_carveW || (uint)lz >= (uint)_carveD) return false;
        return _carve[(ly * _carveD + lz) * _carveW + lx];
    }

    /// <summary>Whether a cell is ground inside a building's outer wall.</summary>
    public bool IsWall(int x, int y, int z)
    {
        if (Walls == null) return false;
        int ly = y - _carveY;
        if ((uint)ly >= (uint)_carveH) return false;
        int lx = (int)Math.Floor(Wrap(x - _carveX + 0.5 - _carveW * 0.5, _width) + _carveW * 0.5);
        int lz = (int)Math.Floor(Wrap(z - _carveZ + 0.5 - _carveD * 0.5, _height) + _carveD * 0.5);
        if ((uint)lx >= (uint)_carveW || (uint)lz >= (uint)_carveD) return false;
        return Walls[(ly * _carveD + lz) * _carveW + lx];
    }

    /// <summary>Whether an opened cell has a wall beside it and no open ground: nothing but the wall holds the surface next to it. (Beside the ground outside, as in a gap in a wall, it must mirror that ground or the surface leaves the wall's line.)</summary>
    public bool WalledIn(int x, int y, int z)
    {
        if (Walls == null) return false;
        bool wall = false;
        for (int k = 0; k < 4; k++)
        {
            int nx = x + (k == 0 ? -1 : k == 1 ? 1 : 0), nz = z + (k == 2 ? -1 : k == 3 ? 1 : 0);
            if (IsWall(nx, y, nz)) wall = true;
            else if (!IsCarved(nx, y, nz)) return false;
        }
        return wall;
    }

    /// <summary>The floor of every room it digs below ground, for <see cref="PlanetTerrainSource.Floods"/> (<see cref="DugFloors(bool[], int, int, int, int, int, int, int)"/>).</summary>
    public System.Collections.Generic.IEnumerable<System.Numerics.Vector3> DugFloors() => DugFloors(_carve, _carveX, _carveY, _carveZ, _carveW, _carveH, _carveD, PadY);

    /// <summary>
    /// The floor of every room a carve digs below a pad, world metres: the bottom of each carved cell under the layer a ground
    /// floor sits in (the pad's top cell, poi-generator's Assembler.GroundY) that has no carved cell beneath it, at the cell's
    /// middle. A place standing on its pad digs only that layer, and has none. The carve as a stamp holds it (layers of rows from
    /// the box's corner).
    /// </summary>
    public static System.Collections.Generic.IEnumerable<System.Numerics.Vector3> DugFloors(bool[] carve, int x0, int y0, int z0, int w, int h, int d, int padY)
    {
        if (carve == null) yield break;
        for (int y = 0; y < h && y0 + y < padY - 1; y++)
        for (int z = 0; z < d; z++)
        for (int x = 0; x < w; x++)
        {
            int i = (y * d + z) * w + x;
            if (carve[i] && (y == 0 || !carve[i - w * d])) yield return new System.Numerics.Vector3(x0 + x + 0.5f, y0 + y, z0 + z + 0.5f);
        }
    }

    /// <summary>Lowest world y any carved cell reaches, or <see cref="PadY"/> when nothing is carved.</summary>
    public int CarveBottom => Shape == StampShape.Road ? (_boreBottom == float.MaxValue ? PadY : (int)MathF.Floor(_boreBottom) - 1)
        : _carve != null ? _carveY : PadY - (Shape is StampShape.Bowl or StampShape.Furrow or StampShape.Pit ? (int)Math.Ceiling(Depth) + 1 : 0);


    // ---- shapes beyond the flat pad ----------------------------------------------------------
    // A stamp is a pad unless it says otherwise. The others ground a place in its landscape and
    // compose with any pad under them (Compose applies them in list order): a crater bowl, terraces
    // stepping down a slope, an approach cut, a tilt that half-buries a ruin, an impact furrow.

    /// <summary>The made ground on a pad: concrete or tarmac aprons, gravel or packed dirt yards, or the land's own ground (Natural).</summary>
    public StampSurface Surface { get; init; } = StampSurface.Natural;
    /// <summary>How long it has been left: 0 kept up, 1 a century of weather (cracked, sand and weeds drifted over).</summary>
    public float Wear { get; init; }
    /// <summary>Open ground with nothing built on it (a park): the land's plants grow on it, grass always, trees once it's worn past keeping.</summary>
    public bool Wild { get; init; }
    /// <summary>Its made ground is drawn by the terrain shader from <see cref="GroundPatch"/>es (set when they are planned): the mesh's colours leave it to them.</summary>
    public bool Painted { get; set; }

    /// <summary>The stamp's shape: Pad (the default), Bowl, Terraces, Cut, Tilt or Furrow.</summary>
    public StampShape Shape { get; init; } = StampShape.Pad;
    /// <summary>Bowl: radius, depth below the pad and rim height above it. Furrow: depth.</summary>
    public float Radius { get; init; }
    public float Depth { get; init; }
    public float Rim { get; init; }
    /// <summary>Terraces, Cut, Tilt, Furrow: the way out from the place (unit vector), and the strip's length and width.</summary>
    public float DirX { get; init; }
    public float DirZ { get; init; }
    public float Length { get; init; }
    public float Width { get; init; }
    /// <summary>Terraces: the drop of each step. Cut: the grade (metres up per metre out). Tilt: metres up per metre in.</summary>
    /// <summary>Cut: how far across the footprint the strip runs from its centre line (to line it up with the way in).</summary>
    public float Shift { get; init; }
    public float Step { get; init; } = 1.5f;
    public float Grade { get; init; }
    /// <summary>Directional shapes: a box (world cells) they never touch, normally the place's own footprint, so they shape only the land round it.</summary>
    public int KeepMinX { get; init; }
    public int KeepMinZ { get; init; }
    public int KeepMaxX { get; init; }
    public int KeepMaxZ { get; init; }

    bool Kept(double x, double z)
    {
        if (KeepMaxX <= KeepMinX) return false;
        double dx = Wrap(x - (KeepMinX + KeepMaxX) * 0.5, _width), dz = Wrap(z - (KeepMinZ + KeepMaxZ) * 0.5, _height);
        return Math.Abs(dx) < (KeepMaxX - KeepMinX) * 0.5 && Math.Abs(dz) < (KeepMaxZ - KeepMinZ) * 0.5;
    }

    const float TreadWidth = 6f, StripBlend = 4f;
    /// <summary>
    /// The longest a terrace or an approach cut eases back to the land. It must stay inside the reach
    /// the stamp is indexed by: past that the stamp stops applying at a 64 m bucket's edge, however
    /// high its fill stands there, and leaves a cliff along the bucket's side.
    /// </summary>
    const float EaseMax = 36f;

    /// <summary>How far from the footprint centre the stamp can reach on each axis, whatever its shape.</summary>
    double ShapeReach => Shape switch
    {
        StampShape.Bowl => Radius * 1.5 + Blend,
        StampShape.Terraces => Math.Max(_halfX, _halfZ) + Length * 2 + Width + 40,
        StampShape.Cut => Math.Max(_halfX, _halfZ) + Length * 2 + Width + 40,
        StampShape.Furrow => Math.Max(_halfX, _halfZ) + Length + Width + StripBlend,
        StampShape.Pit => Radius + Length + Width + Depth * 2,
        StampShape.Road => Math.Max(_halfX, _halfZ) + HalfWidth + BankMax + StripBlend,
        _ => Math.Max(Clear > 0f ? Clear + ClearReach : 0, RisesReach()),
    };

    /// <summary>
    /// A circle round its middle, m, that nothing set down as the ground streams in (a crown, a boulder, an ore tell, the world's
    /// dressing) reaches into: its ground and the sky over it kept clear (a buried bunker's way out). 0: none.
    /// </summary>
    public float Clear { get; init; }

    /// <summary>The widest reach anything set down asks <see cref="Clears"/> with (a big crown), m: the stamp is found that far past its circle.</summary>
    const float ClearReach = 24f;

    /// <summary>Whether something this far across (a crown, a boulder, a stall) at a point reaches into its clear circle.</summary>
    public bool Clears(double x, double z, float reach)
    {
        if (Clear <= 0f) return false;
        Offset(x, z, out double dx, out double dz);
        return dx * dx + dz * dz < (double)(Clear + reach) * (Clear + reach);
    }

    /// <summary>Along the stamp's direction from the footprint's edge (t), and across it (s).</summary>
    void Strip(double x, double z, out double t, out double s)
    {
        Offset(x, z, out double dx, out double dz);
        double along = dx * DirX + dz * DirZ;
        double half = Math.Abs(DirX) * _halfX + Math.Abs(DirZ) * _halfZ;
        t = along - half;
        s = Math.Abs(-dx * DirZ + dz * DirX - Shift);
    }

    static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

    /// <summary>The height this stamp wants at a point and how much it applies there, given the height so far.</summary>
    float Shaped(float height, double x, double z, float padWeight = 0f)
    {
        if (Shape == StampShape.Buried) return Raised(height, x, z);
        if (Shape != StampShape.Pad && Kept(x, z)) return height;
        switch (Shape)
        {
            case StampShape.Bowl:
            {
                // A crater: a glassy bowl, a thrown rim, then back to the land round it.
                Offset(x, z, out double dx, out double dz);
                float d = (float)Math.Sqrt(dx * dx + dz * dz), rw = Radius * 0.5f;
                float target = PadY + CraterShape.Profile(d / Radius, Depth, Rim), w = 1f;
                if (d > Radius + rw) w = 1f - Smooth((d - Radius - rw) / Blend);
                return height + (target - height) * w;
            }
            case StampShape.Terraces:
            {
                // Steps down the slope from the pad: level treads, smooth risers, only ever filling.
                Strip(x, z, out double t, out double s);
                if (t < 0) return height;
                float u = (float)t / TreadWidth, k = MathF.Floor(u);
                float target = PadY - Step * (k + Smooth((u - k - 0.4f) / 0.6f));
                if (target <= height) return height;
                // Past the strip's end and sides the fill eases off over a run long enough to stay walkable.
                float ease = MathF.Min(EaseMax, MathF.Max(StripBlend, (target - height) * 3.5f));
                if (t > Length + ease || s > Width / 2 + ease) return height;
                float w = (1f - Smooth(((float)s - Width / 2) / ease)) * (1f - Smooth(((float)t - Length) / ease));
                return height + (target - height) * w;
            }
            case StampShape.Cut:
            {
                // An approach cut: a road bed out from the way in at an easy grade, cut into the hill or built up.
                Strip(x, z, out double t, out double s);
                if (t < -Apron) return height;
                float target = PadY + Grade * (float)Math.Max(0, Math.Min(t, Length));
                // Its banks and end ease back to the land over a run long enough to stay walkable.
                float ease = MathF.Min(EaseMax, MathF.Max(StripBlend, MathF.Abs(target - height) * 2.5f));
                if (t > Length + ease || s > Width / 2 + ease) return height;
                float w = (1f - Smooth(((float)s - Width / 2) / ease)) * (1f - Smooth(((float)t - Length) / ease));
                return height + (target - height) * w;
            }
            case StampShape.Tilt:
            {
                // Half-buried: the ground rises across the footprint away from the way in.
                float w = Weight(x, z);
                if (w <= 0f) return height;
                Offset(x, z, out double dx, out double dz);
                double along = dx * DirX + dz * DirZ;
                double half = Math.Abs(DirX) * _halfX + Math.Abs(DirZ) * _halfZ;
                // Shift: how far in from the low edge the rise starts (the way in stays at the pad's height).
                float target = PadY + Grade * (float)Math.Clamp(along + half - Shift, 0, 2 * half);
                return height + (target - height) * w;
            }
            case StampShape.Road:
            {
                // A road bed: its deck along the path (cut into rising ground, built up over dips),
                // banks easing back to the land at a walkable slope. Tunnels leave the ground alone
                // (their mouths are faces in the slope); under a bridge the ground is the land's own,
                // except where the embankment's end spills down under it round the abutment.
                if (!NearestOnPath(x, z, out _, out _, out RoadSpan span) || span == RoadSpan.Tunnel) return height;
                if (!Bed(x, z, out float s, out float target, out float mouth)) return height;
                // A century of frost and roots buckles a neglected deck: a gentle heave, never a step.
                if (Buckle > 0f) target += Buckle * (Heave(x, z) * 2f - 1f);
                // Near a tunnel the cutting opens out to the portal's width, its banks drawing in to the portal's
                // walls, so they meet the slope over the bore without a cliff across it where the road stops
                // changing the ground.
                float bed = HalfWidth;
                float ease = MathF.Min(BankMax, MathF.Max(StripBlend, MathF.Abs(target - height) * 2.2f));
                if (mouth < MouthBox + MouthFade)
                {
                    float far = Math.Clamp((mouth - MouthBox) / MouthFade, 0f, 1f);
                    ease = MathF.Max(MouthEase, ease * far);
                    bed = CuttingHalf(far);
                }
                if (s <= bed) return target;
                // A waterfront road: on its wall's side the top runs on to the wall's line, and past it the
                // land is its own, dropping to the water in front of the wall (InfraLayer draws the wall's face).
                if (WallSide != 0 && SideOf(x, z) == WallSide) return s <= bed + WallStep ? target : height;
                if (s >= bed + ease) return height;
                // A place's ground blending out over a road's banks: the banks give way to it as it comes in,
                // so a pad above or below the road meets it in a slope, not a step along the pad's edge.
                float w = (1f - Smooth((s - bed) / ease)) * (1f - padWeight * Smooth((s - bed) / MathF.Min(ease, 12f)));
                return height + (target - height) * w;
            }
            case StampShape.Pit:
            {
                // A recessed pad: a level floor Depth under the pad within Radius (its wall stands round the edge), and a
                // ramp down to it Width wide along Dir from the rim over Length, its sides easing back to the land.
                Offset(x, z, out double dx, out double dz);
                double r = Math.Sqrt(dx * dx + dz * dz);
                if (r <= Radius) return PadY - Depth;
                double t = dx * DirX + dz * DirZ - Math.Sqrt(Math.Max(0, Radius * Radius - Width * Width / 4)), s = Math.Abs(-dx * DirZ + dz * DirX);
                float ease = Depth * 1.5f;
                if (t < -Width || t > Length || s > Width / 2 + ease) return height;
                float target = PadY - Depth * (1f - Math.Clamp((float)t / Length, 0f, 1f));
                if (target >= height) return height;
                return height + (target - height) * (1f - Smooth(((float)s - Width / 2) / ease));
            }
            case StampShape.Furrow:
            {
                // An impact gouge: a trench ploughed out behind a wreck, deepest where it came to rest.
                Strip(x, z, out double t, out double s);
                if (t < 0 || t > Length || s > Width / 2) return height;
                float across = (float)(s / (Width / 2));
                float rampIn = Math.Min(1f, (float)t / 6f);   // no step where it leaves the wreck
                return height - Depth * rampIn * (1f - (float)t / Length) * (1f - across * across);
            }
            default:
            {
                float w = Weight(x, z);
                return w > 0f ? height + (PadY - height) * w : height;
            }
        }
    }

    // ---- roads ---------------------------------------------------------------------------------
    // A road stamp lays a stretch of road, rail bed or track along a path of points (each with its
    // deck height), and says per stretch whether it lies on the ground, crosses a bridge or runs in a
    // tunnel. Points are metres from the footprint's centre, so the stamp is seam-safe like any other.

    float[] _px, _pz, _py;
    RoadSpan[] _spans;
    float _boreBottom = float.MaxValue;

    /// <summary>Road: half the width of the deck that is laid level across (carriageway and shoulders).</summary>
    public float HalfWidth { get; init; }
    /// <summary>Road: how far its banks may reach beyond the deck (past that, the road sits in a cutting or on an embankment steeper than its banks).</summary>
    public float BankMax { get; init; } = 28f;
    /// <summary>Road: how far its deck heaves up and down (a neglected road's buckling), metres.</summary>
    public float Buckle { get; init; }
    /// <summary>Road: a waterfront road's seawall side (+1 left of its way, -1 right, 0 none): no bank there, the ground left to drop away past the wall's line, <see cref="WallStep"/> beyond the deck.</summary>
    public int WallSide { get; init; }
    /// <summary>How far past a waterfront road's deck its wall's line stands (the walk along the top), metres.</summary>
    public const float WallStep = 1.5f;

    /// <summary>Which side of the path a point lies (+1 left of its way, -1 right), by the nearest stretch.</summary>
    int SideOf(double x, double z)
    {
        Offset(x, z, out double dxd, out double dzd);
        float dx = (float)dxd, dz = (float)dzd, best = float.MaxValue;
        int side = 0;
        for (int i = 0; i + 1 < _px.Length; i++)
        {
            float ax = _px[i], az = _pz[i], ex = _px[i + 1] - ax, ez = _pz[i + 1] - az, len2 = ex * ex + ez * ez;
            float u = len2 > 1e-6f ? Math.Clamp(((dx - ax) * ex + (dz - az) * ez) / len2, 0f, 1f) : 0f;
            float qx = ax + ex * u - dx, qz = az + ez * u - dz, d2 = qx * qx + qz * qz;
            if (d2 >= best) continue;
            best = d2;
            side = ex * (dz - az) - ez * (dx - ax) >= 0 ? 1 : -1;
        }
        return side;
    }

    /// <summary>Smooth noise in [0, 1] on an 8 m lattice that repeats exactly round the planet (so a road heaves the same on both sides of a seam).</summary>
    float Heave(double x, double z)
    {
        int nx = Math.Max(1, (int)Math.Round(_width / 8)), nz = Math.Max(1, (int)Math.Round(_height / 8));
        double gx = (x % _width + _width) % _width / 8, gz = (z % _height + _height) % _height / 8;
        int ix = (int)Math.Floor(gx), iz = (int)Math.Floor(gz);
        float tx = (float)(gx - ix), tz = (float)(gz - iz);
        tx = tx * tx * (3 - 2 * tx);
        tz = tz * tz * (3 - 2 * tz);
        float L(int i, int k) => Hash.Unit(Hash.Of(0x5EA, (i % nx + nx) % nx, (k % nz + nz) % nz));
        float a = L(ix, iz), b = L(ix + 1, iz), c = L(ix, iz + 1), d = L(ix + 1, iz + 1);
        return (a + (b - a) * tx) * (1 - tz) + (c + (d - c) * tx) * tz;
    }

    // ---- buried: cells taken out of the ground, and the ground it brings with it -----------------

    bool[] _columns;
    Rise[] _rises;
    (double X, double Z, float Radius)? _through;

    /// <summary>Buried: whether a point is where its own blocks come up through the ground, so nothing roots there.</summary>
    public bool ComesThrough(double x, double z) =>
        _through is var (tx, tz, r) && Math.Pow(Wrap(x - tx, _width), 2) + Math.Pow(Wrap(z - tz, _height), 2) < r * r;

    /// <summary>
    /// A box of ground a buried stamp brings with it, turned to any heading: raised to its height wherever the land is lower (the
    /// mound over rooms dug below), or, <see cref="Level"/>, cut and filled to it (the ground at a way out). Round the box it eases
    /// back to the land, <see cref="Run"/> metres out for each metre it stands off the land there, and never further than
    /// <see cref="Most"/>. Its middle (<see cref="X"/>, <see cref="Z"/>) is in world metres; its own x runs along
    /// (<see cref="AlongX"/>, <see cref="AlongZ"/>), a unit vector, and its own z a quarter turn on from that, as a yaw turns them.
    /// </summary>
    public readonly record struct Rise(double X, double Z, float AlongX, float AlongZ, float HalfX, float HalfZ, float Y, bool Level, float Most)
    {
        /// <summary>Metres out per metre up or down where it eases back to the land (21 degrees at its steepest, <see cref="Ease"/>).</summary>
        public const float Run = 5.2f;

        /// <summary>How far past its box's edge a point is, given its offset from the middle.</summary>
        float Out(double dx, double dz)
        {
            float lx = (float)(dx * AlongX + dz * AlongZ), lz = (float)(dz * AlongX - dx * AlongZ);
            float ox = MathF.Max(0f, MathF.Abs(lx) - HalfX), oz = MathF.Max(0f, MathF.Abs(lz) - HalfZ);
            return MathF.Sqrt(ox * ox + oz * oz);
        }

        /// <summary>The ground at an offset from its middle, given the height so far.</summary>
        public float Apply(float height, double dx, double dz)
        {
            float off = Y - height;
            if (!Level && off <= 0f) return height;
            float run = Math.Clamp(Run * MathF.Abs(off), 1f, Most), d = Out(dx, dz);
            return d >= run ? height : height + off * (1f - Ease(d / run));
        }

        /// <summary>
        /// Its ease back to the land, 0 to 1 over its run: two parabolas, the least bend a rise over its run can have (a third
        /// less than a smoothstep's), so ground read off a 2 m grid between its points (the creatures' own) sags under it the least.
        /// </summary>
        static float Ease(float t) => t < 0.5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);

        /// <summary>Whether it can change the ground at an offset from its middle, or comes within a margin of it.</summary>
        public bool Reaches(double dx, double dz, float margin = 0f) => Out(dx, dz) < Most + margin;
    }

    /// <summary>The ground with its rises laid over it in order (a site's plan reads it so, before its stamp is made).</summary>
    public static float Raised(System.Collections.Generic.IReadOnlyList<Rise> rises, float height, double x, double z, double planetWidth, double planetHeight)
    {
        foreach (Rise r in rises) height = r.Apply(height, Wrap(x - r.X, planetWidth), Wrap(z - r.Z, planetHeight));
        return height;
    }

    float Raised(float height, double x, double z) => _rises == null ? height : Raised(_rises, height, x, z, _width, _height);

    bool Raises(double x, double z)
    {
        if (_rises == null) return false;
        foreach (Rise r in _rises)
            if (r.Reaches(Wrap(x - r.X, _width), Wrap(z - r.Z, _height))) return true;
        return false;
    }

    /// <summary>How far from its middle its rises reach.</summary>
    double RisesReach()
    {
        double most = 0;
        if (_rises != null)
            foreach (Rise r in _rises)
                most = Math.Max(most, Math.Sqrt(Math.Pow(Wrap(r.X - _cx, _width), 2) + Math.Pow(Wrap(r.Z - _cz, _height), 2)) + Math.Sqrt(r.HalfX * r.HalfX + r.HalfZ * r.HalfZ) + r.Most);
        return most;
    }

    /// <summary>
    /// Cells opened underground: a stretch of sewer, a station, the sleepers' bunker. carve holds height layers of sizeZ rows of
    /// sizeX cells. With no <paramref name="rises"/> the surface is left as it is: its weight is the merest trace over a column it
    /// opens, and nothing elsewhere, so chunks look for its cells and the ground, flora and made surfaces above go on as they were.
    /// Its <paramref name="rises"/> are the ground it brings with it (<see cref="Rise"/>), the same trace of weight wherever they
    /// reach, so no cave undercuts them. <paramref name="clear"/> (m, 0 none) keeps that far round its cells clear: its
    /// <see cref="Clear"/> circle round them, and its footprint the square round that circle, so what is planned round places
    /// (which keeps off their footprints) keeps off it. <paramref name="through"/> is where its own blocks come up through the ground
    /// (<see cref="ComesThrough"/>).
    /// </summary>
    public static TerrainStamp Buried(string name, int minX, int minZ, int sizeX, int sizeZ, int bottomY, int height, bool[] carve, double planetWidth, double planetHeight, int clear = 0, Rise[] rises = null, (double X, double Z, float Radius)? through = null)
    {
        // (The circle's square: about the cells' middle, a whole number of metres each way.)
        int reach = clear > 0 ? (int)Math.Ceiling(Math.Sqrt((double)sizeX * sizeX + (double)sizeZ * sizeZ) * 0.5 + clear) : 0;
        int cx = minX + sizeX / 2, cz = minZ + sizeZ / 2;
        var t = new TerrainStamp(name, clear > 0 ? cx - reach : minX, clear > 0 ? cz - reach : minZ, clear > 0 ? cx + reach : minX + sizeX, clear > 0 ? cz + reach : minZ + sizeZ,
            bottomY + height, 0f, 0f, planetWidth, planetHeight, minX, bottomY, minZ, sizeX, height, sizeZ, carve)
        {
            Shape = StampShape.Buried,
            Clear = reach,
        };
        t._rises = rises;
        t._through = through;
        var columns = new bool[sizeX * sizeZ];
        for (int y = 0; y < height; y++)
            for (int z = 0; z < sizeZ; z++)
                for (int x = 0; x < sizeX; x++)
                    if (carve[(y * sizeZ + z) * sizeX + x]) columns[z * sizeX + x] = true;
        t._columns = columns;
        return t;
    }

    bool OverCarve(double x, double z)
    {
        int lx = (int)Math.Floor(Wrap(x - _carveX - _carveW * 0.5, _width) + _carveW * 0.5);
        int lz = (int)Math.Floor(Wrap(z - _carveZ - _carveD * 0.5, _height) + _carveD * 0.5);
        return (uint)lx < (uint)_carveW && (uint)lz < (uint)_carveD && _columns[lz * _carveW + lx];
    }

    /// <summary>
    /// Road, near a tunnel's mouth: the covered box from the portal's face to the mouth, how far past
    /// that the banks draw in, and how steep they end up (retained by the portal's wing walls).
    /// </summary>
    public const float MouthBox = 8f, MouthFade = 14f, MouthEase = 1.4f;

    float[] _mouth;

    /// <summary>A cutting's half-width as it nears a portal: <paramref name="far"/> 0 at the portal's face, 1 where it's plain road again.</summary>
    public float CuttingHalf(float far) => HalfWidth + (BoreHalfWidth + MouthRoom - HalfWidth) * (1f - far);

    /// <summary>How far the cutting stands open past the bore at the portal's face: the piers' width and a little.</summary>
    public const float MouthRoom = 3.2f;

    /// <summary>Road: a tunnel's bore, half its width and its height over the deck.</summary>
    public float BoreHalfWidth { get; init; } = 4f;
    public float BoreHeight { get; init; } = 6f;

    /// <summary>
    /// A road stamp along a path of world points (x, z continuous across a seam, y the deck) with
    /// one span kind per stretch (point i to i + 1). Its footprint is the path's bounding box.
    /// </summary>
    public static TerrainStamp Road(string name, System.Collections.Generic.IReadOnlyList<double> xs, System.Collections.Generic.IReadOnlyList<double> zs,
        System.Collections.Generic.IReadOnlyList<float> ys, System.Collections.Generic.IReadOnlyList<RoadSpan> spans,
        float halfWidth, StampSurface surface, float wear, double planetWidth, double planetHeight, float boreHalfWidth = 4f, float boreHeight = 6f, float buckle = 0f,
        System.Collections.Generic.IReadOnlyList<float> mouth = null, int wallSide = 0)
    {
        double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue;
        for (int i = 0; i < xs.Count; i++)
        {
            x0 = Math.Min(x0, xs[i]); x1 = Math.Max(x1, xs[i]);
            z0 = Math.Min(z0, zs[i]); z1 = Math.Max(z1, zs[i]);
        }
        // Whole cells round the path, moved by whole planets so the centre is on the map.
        double shiftX = Math.Floor((x0 + x1) * 0.5 / planetWidth) * planetWidth, shiftZ = Math.Floor((z0 + z1) * 0.5 / planetHeight) * planetHeight;
        int minX = (int)Math.Floor(x0 - shiftX), maxX = (int)Math.Ceiling(x1 - shiftX) + 1, minZ = (int)Math.Floor(z0 - shiftZ), maxZ = (int)Math.Ceiling(z1 - shiftZ) + 1;
        float lowest = float.MaxValue;
        foreach (float y in ys) lowest = Math.Min(lowest, y);
        var t = new TerrainStamp(name, minX, minZ, maxX, maxZ, (int)MathF.Floor(lowest), 0f, 0f, planetWidth, planetHeight)
        {
            Shape = StampShape.Road, HalfWidth = halfWidth, Surface = surface, Wear = wear, BoreHalfWidth = boreHalfWidth, BoreHeight = boreHeight, Buckle = buckle, WallSide = wallSide,
        };
        int n = xs.Count;
        t._px = new float[n];
        t._pz = new float[n];
        t._py = new float[n];
        for (int i = 0; i < n; i++)
        {
            t._px[i] = (float)(xs[i] - shiftX - t._cx);
            t._pz[i] = (float)(zs[i] - shiftZ - t._cz);
            t._py[i] = ys[i];
        }
        if (mouth != null)
        {
            t._mouth = new float[n];
            for (int i = 0; i < n; i++) t._mouth[i] = mouth[i];
        }
        t._spans = new RoadSpan[Math.Max(0, n - 1)];
        for (int i = 0; i + 1 < n; i++)
        {
            t._spans[i] = spans[i];
            if (spans[i] == RoadSpan.Tunnel) t._boreBottom = Math.Min(t._boreBottom, Math.Min(ys[i], ys[i + 1]));
        }
        return t;
    }

    /// <summary>The path's points (metres from the centre) and deck heights, and each stretch's span (read-only views).</summary>
    public int PathCount => _px?.Length ?? 0;
    public (float X, float Z, float Y) PathPoint(int i) => (_px[i], _pz[i], _py[i]);
    public RoadSpan PathSpan(int i) => _spans[i];

    /// <summary>
    /// The nearest point of the path to a world point: how far off it is, the deck height there and
    /// the span it is on. False when the point is beyond the stamp's reach or the path is empty.
    /// </summary>
    public bool NearestOnPath(double x, double z, out float distance, out float deck, out RoadSpan span, bool groundOnly = false, bool skipTunnels = false)
    {
        distance = float.MaxValue;
        deck = 0f;
        span = RoadSpan.Ground;
        if (_px == null || _px.Length < 2) return false;
        Offset(x, z, out double dxd, out double dzd);
        float reach = HalfWidth + BankMax + StripBlend;
        if (Math.Abs(dxd) > _halfX + reach || Math.Abs(dzd) > _halfZ + reach) return false;
        float dx = (float)dxd, dz = (float)dzd;
        float best = float.MaxValue;
        for (int i = 0; i + 1 < _px.Length; i++)
        {
            if (groundOnly && _spans[i] != RoadSpan.Ground || skipTunnels && _spans[i] == RoadSpan.Tunnel) continue;
            float ax = _px[i], az = _pz[i], bx = _px[i + 1], bz = _pz[i + 1];
            float ex = bx - ax, ez = bz - az, len2 = ex * ex + ez * ez;
            float u = len2 > 1e-6f ? Math.Clamp(((dx - ax) * ex + (dz - az) * ez) / len2, 0f, 1f) : 0f;
            float qx = ax + ex * u - dx, qz = az + ez * u - dz, d2 = qx * qx + qz * qz;
            if (d2 >= best) continue;
            best = d2;
            deck = _py[i] + (_py[i + 1] - _py[i]) * u;
            span = _spans[i];
        }
        if (best == float.MaxValue) return false;
        distance = MathF.Sqrt(best);
        return true;
    }

    /// <summary>
    /// The road bed at a point: how far off its ground stretches are, and their deck and distance from a
    /// tunnel's mouth, each blended along the road by how near every stretch is. Nearest-point values jump
    /// across the inside of a bend, where two stretches are equally near; these don't, so banks run smooth
    /// round a bend. On the bed itself the nearest stretch all but decides it.
    /// </summary>
    bool Bed(double x, double z, out float distance, out float deck, out float mouth)
    {
        distance = float.MaxValue;
        deck = 0f;
        mouth = float.MaxValue;
        if (_px == null || _px.Length < 2) return false;
        Offset(x, z, out double dxd, out double dzd);
        float reach = HalfWidth + BankMax + StripBlend;
        if (Math.Abs(dxd) > _halfX + reach || Math.Abs(dzd) > _halfZ + reach) return false;
        float dx = (float)dxd, dz = (float)dzd;
        float best = float.MaxValue, total = 0f, decks = 0f, mouths = 0f;
        for (int i = 0; i + 1 < _px.Length; i++)
        {
            if (_spans[i] != RoadSpan.Ground) continue;
            float ax = _px[i], az = _pz[i], bx = _px[i + 1], bz = _pz[i + 1];
            float ex = bx - ax, ez = bz - az, len2 = ex * ex + ez * ez;
            float u = len2 > 1e-6f ? Math.Clamp(((dx - ax) * ex + (dz - az) * ez) / len2, 0f, 1f) : 0f;
            float qx = ax + ex * u - dx, qz = az + ez * u - dz, d2 = qx * qx + qz * qz;
            best = MathF.Min(best, d2);
            float near = d2 + 0.25f, w = 1f / (near * near * near);
            total += w;
            decks += w * (_py[i] + (_py[i + 1] - _py[i]) * u);
            mouths += w * (_mouth != null ? _mouth[i] + (_mouth[i + 1] - _mouth[i]) * u : float.MaxValue / 1e6f);
        }
        if (best == float.MaxValue) return false;
        distance = MathF.Sqrt(best);
        deck = decks / total;
        mouth = mouths / total;
        return true;
    }

    float RoadWeight(double x, double z)
    {
        if (!NearestOnPath(x, z, out float s, out _, out RoadSpan span)) return 0f;
        // A tunnel only keeps caves out of its bore's way, and a bridge keeps trees from growing up through its
        // deck (a trace of weight each); the ground itself is left as it was.
        if (span == RoadSpan.Tunnel) return s <= BoreHalfWidth + 2f ? 0.01f : 0f;
        if (span == RoadSpan.Bridge) return s <= HalfWidth + 3f ? 0.01f : 0f;
        if (s <= HalfWidth) return 1f;
        const float Edge = 3f;
        return s >= HalfWidth + Edge ? 0f : 1f - Smooth((s - HalfWidth) / Edge);
    }

    /// <summary>Whether a point is inside a tunnel's bore: under an arched roof over the deck, within its width.</summary>
    bool InBore(double x, double y, double z)
    {
        if (_boreBottom == float.MaxValue || y < _boreBottom - 1) return false;
        if (!NearestOnPath(x, z, out float s, out float deck, out RoadSpan span) || span != RoadSpan.Tunnel || s > BoreHalfWidth) return false;
        float across = s / BoreHalfWidth, roof = BoreHeight - 1.5f * across * across;
        return y >= deck && y < deck + roof;
    }

    /// <summary>The ground height at a point with this stamp laid over <paramref name="height"/>: eased toward the pad by its weight.</summary>
    public float Apply(float height, double x, double z) => Shaped(height, x, z);

    /// <summary>A road stamp over ground a place's pad is blending into, by that pad's weight here.</summary>
    public float Apply(float height, double x, double z, float padWeight) => Shaped(height, x, z, padWeight);

    /// <summary>
    /// How stamps combine, the one rule every height query uses: in list order, each eases the
    /// height so far toward its own target by its own weight. Off its footprint and apron a stamp
    /// only blends, so pads that overlap meet smoothly, and a later stamp (a road, a rail bed laid
    /// after the places it serves) wins wherever its weight is 1. Order the list by what should win.
    /// Road stamps count together, weighted by how near each one's deck is: on its own deck a road is
    /// exact, and between two (the legs of a switchback, a road beside a railway) the ground runs from
    /// one to the other as a slope, however far apart their heights, never a step along the line
    /// halfway between them.
    /// </summary>
    public static float Compose(System.Collections.Generic.IReadOnlyList<TerrainStamp> stamps, float natural, double x, double z)
    {
        float pad = PadWeight(stamps, null, x, z);
        float h = natural;
        bool roads = false;
        for (int i = 0; i < stamps.Count; i++)
        {
            if (stamps[i].Shape != StampShape.Road) h = stamps[i].Apply(h, x, z);
            else if (!roads)
            {
                roads = true;
                if (pad < 1f) h = ApplyRoads(stamps, null, h, x, z, pad);
            }
        }
        return h;
    }

    /// <summary>The ground under every road stamp near a point, together: each one's result, by the inverse square of how far its deck's edge is.</summary>
    public static float ApplyRoads(System.Collections.Generic.IReadOnlyList<TerrainStamp> stamps, int[] only, float height, double x, double z, float padWeight)
    {
        float sum = 0f, total = 0f;
        int n = only?.Length ?? stamps.Count;
        for (int k = 0; k < n; k++)
        {
            TerrainStamp t = stamps[only != null ? only[k] : k];
            if (t.Shape != StampShape.Road || !t.NearestOnPath(x, z, out float d, out _, out _, skipTunnels: true)) continue;
            float edge = MathF.Max(0f, d - t.HalfWidth), reach = t.BankMax + StripBlend;
            if (edge >= reach) continue;
            float fade = 1f - edge / reach, w = fade * fade / (edge * edge + 0.0025f);
            sum += w * t.Apply(height, x, z, padWeight);
            total += w;
        }
        return total > 0f ? sum / total : height;
    }

    /// <summary>How much of a place's pad applies at a point, the most of any: 1 on a footprint and its apron, easing to 0 over its blend.</summary>
    public static float PadWeight(System.Collections.Generic.IReadOnlyList<TerrainStamp> stamps, int[] only, double x, double z)
    {
        float most = 0f;
        int n = only?.Length ?? stamps.Count;
        for (int k = 0; k < n; k++)
        {
            TerrainStamp t = stamps[only != null ? only[k] : k];
            if (t.Shape == StampShape.Pad) most = Math.Max(most, t.Weight(x, z));
        }
        return most;
    }

    /// <summary>Whether a point is on a place's footprint or apron: roads never change the ground there (the place's pad rules it).</summary>
    public static bool OnPad(System.Collections.Generic.IReadOnlyList<TerrainStamp> stamps, int[] only, double x, double z)
    {
        int n = only?.Length ?? stamps.Count;
        for (int k = 0; k < n; k++)
        {
            TerrainStamp t = stamps[only != null ? only[k] : k];
            if (t.Shape == StampShape.Pad && t.Weight(x, z) >= 1f) return true;
        }
        return false;
    }

    /// <summary>The road stamp (index into <paramref name="stamps"/>, or among <paramref name="only"/> when given) whose path, tunnels aside, is nearest a point; -1 if none reaches it.</summary>
    public static int NearestRoad(System.Collections.Generic.IReadOnlyList<TerrainStamp> stamps, int[] only, double x, double z)
    {
        int best = -1;
        float bestD = float.MaxValue;
        int n = only?.Length ?? stamps.Count;
        for (int k = 0; k < n; k++)
        {
            int i = only != null ? only[k] : k;
            TerrainStamp t = stamps[i];
            if (t.Shape != StampShape.Road || !t.NearestOnPath(x, z, out float d, out _, out _, skipTunnels: true) || d >= bestD) continue;
            bestD = d;
            best = i;
        }
        return best;
    }

    static double Wrap(double d, double span)
    {
        d %= span;
        if (d > span * 0.5) d -= span;
        else if (d < -span * 0.5) d += span;
        return d;
    }
}
