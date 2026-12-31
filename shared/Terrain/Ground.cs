using System;
using System.Collections.Generic;
using System.Numerics;
using TerrainDigging.Terrain;

namespace GalHack.Terrain;

/// <summary>What one edit did, in the frame it was made in.</summary>
public sealed class PlanetEdit
{
    public readonly EditKind Kind;

    /// <summary>Cells removed, once each, where the edit was made (not their copies across a seam).</summary>
    public readonly List<RemovedCell> Removed = new();

    /// <summary>Every chunk whose mesh changed, copies across the seams included.</summary>
    public readonly HashSet<Int3> DirtyChunks = new();

    public int AlreadyAir, Bedrock, Anchored, Outside;

    public PlanetEdit(EditKind kind) => Kind = kind;

    public Verdict Headline =>
        Removed.Count > 0 ? Verdict.Removable
        : Bedrock > 0 ? Verdict.Bedrock
        : Anchored > 0 ? Verdict.Anchored
        : Outside > 0 ? Verdict.OutsideWorld
        : Verdict.AlreadyAir;
}

/// <summary>Where a line meets the ground: the point, the solid cell, the face it entered by and how far along.</summary>
public readonly record struct GroundHit(Vector3 Point, Int3 Cell, Int3 Face, float Distance);

/// <summary>
/// One diggable body's ground (ARCHITECTURE.md 6, Ground; T2.3 slice 3a): the one way anything asks what the ground is
/// (<see cref="Natural"/>, <see cref="Top"/>, <see cref="Material(Int3)"/>, <see cref="Solid"/>, <see cref="Ray"/>) and the one way
/// it changes. Its voxels are terrain-digging's <see cref="ChunkStore"/> (all its rules: remove-only, bedrock, anchors, grow-only
/// diffs, audited saves) over a <see cref="PlanetTerrainSource"/>, made to work on a torus. Every read answers from the seed plus
/// every edit, wherever it is: a chunk nobody has streamed is made from the seed when first asked, its edits applied, never taken
/// for solid; so it holds in a world with no interest point and never reads the streamed collision.
///
/// The store works in one flat frame: the planet itself (x in [0, width), z in [0, height)) plus
/// a band of <see cref="GhostChunks"/> chunks beyond each edge. A ghost chunk is a second copy of
/// the chunk on the far side of the seam: the source generates identical cells for it, and every
/// edit is applied to every copy of each cell it touches. So a hole dug right on a seam shows on
/// both sides, meshes on either side of a seam read the same neighbours, and a player near a seam
/// can be simulated entirely in the frame, then moved by a whole planet width when they cross.
///
/// Main thread only, like the store (<see cref="Natural"/> from any thread).
/// </summary>
public sealed class Ground
{
    public const int S = ChunkStore.Size;

    /// <summary>Ghost chunks beyond each seam: more than the voxel streaming radius plus slack.</summary>
    public const int GhostChunks = 8;

    /// <summary>Lowest and highest chunk y any planet uses (-1 km to 2.5 km).</summary>
    public const int MinChunkY = -64, MaxChunkY = 160;

    /// <summary>The largest planet, in chunks (64 x 32 km).</summary>
    const int MaxChunksX = 4000, MaxChunksZ = 2000;

    public readonly PlanetTerrainSource Source;
    public readonly ChunkStore Store;
    public readonly int Width, Height, ChunksX, ChunksZ;

    /// <summary>Chunks every edit has marked dirty, by canonical column: streaming must mesh these even below the surface.</summary>
    readonly Dictionary<long, SortedSet<int>> _touched = new();

    /// <summary>
    /// Widens terrain-digging's world bounds once, for every planet: big enough for the largest
    /// planet plus its ghost band. Edits never land outside a planet's own frame because every
    /// position goes through this class.
    /// </summary>
    public static void ConfigureWorldBounds()
    {
        var bounds = new CellBox(new Int3(-GhostChunks, MinChunkY, -GhostChunks), new Int3(MaxChunksX + GhostChunks, MaxChunkY, MaxChunksZ + GhostChunks));
        if (!ChunkStore.WorldChunks.Equals(bounds)) ChunkStore.SetWorldBounds(bounds);
    }

    public Ground(PlanetTerrainSource source)
    {
        ConfigureWorldBounds();
        Source = source;
        Store = new ChunkStore(source);
        Width = source.Width;
        Height = source.Height;
        ChunksX = source.ChunksX;
        ChunksZ = source.ChunksZ;
    }

    // ---- Frame and copies -----------------------------------------------------------------

    /// <summary>Whether a cell lies in this planet's frame: the planet plus its ghost band.</summary>
    public bool InFrame(Int3 cell) =>
        cell.X >= -GhostChunks * S && cell.X < Width + GhostChunks * S &&
        cell.Z >= -GhostChunks * S && cell.Z < Height + GhostChunks * S &&
        cell.Y >= MinChunkY * S && cell.Y < MaxChunkY * S;

    public Int3 Canonical(Int3 cell) => new(Mod(cell.X, Width), cell.Y, Mod(cell.Z, Height));

    // ---- Reads: what the ground is, here ---------------------------------------------------
    // Points are in the frame (a copy past the ghost band is read at its canonical copy, which holds the same edits).

    /// <summary>A body's frame holds every point over it: a planet wraps, so every column is on it.</summary>
    public bool Holds(Vector3 p) => true;

    /// <summary>The undug surface at a column: the generator's ground with its places' pads and roads, as it was before any digging. x and z wrap; any thread.</summary>
    public float Natural(double x, double z) => Source.SurfaceHeight(Wrap(x, Width), Wrap(z, Height));

    /// <summary>
    /// Whether the undug surface at a column is only its height, with no ground under it: a shaft, a stairwell or a cave's mouth opens there. (Ground a tunnel or a
    /// room lies deeper under is ground.) Any thread.
    /// </summary>
    public bool Hole(double x, double z)
    {
        x = Wrap(x, Width);
        z = Wrap(z, Height);
        return Source.CellDensity((int)Math.Floor(x), (int)MathF.Floor(Source.SurfaceHeight(x, z) - UnderSkin), (int)Math.Floor(z)) < 0f;
    }

    /// <summary>The cell asked for under a surface is this far down it, m: its middle is under the surface, and never as deep as a tunnel's roof is thick.</summary>
    const float UnderSkin = 0.7f;

    /// <summary>How far over the undug surface a column's face can stand (between cell centres, beside a cliff's wall), m: a column is walked down from there.</summary>
    const float OverNatural = 2f;

    /// <summary>The walk down a column, m a step, and the halvings that find its face once one is met (to 4 mm).</summary>
    const float Step = 0.5f;
    const int Halvings = 7;

    /// <summary>Steps walked down from a height asked before the walk is cut to the undug surface's reach.</summary>
    const int UncappedSteps = 8;

    /// <summary>The most a column is climbed from inside its ground to its face, m.</summary>
    const float MostClimb = 64f;

    /// <summary>
    /// The top of the ground at a column as it stands now, at or under a height: the face it is drawn with (the density's zero,
    /// which its mesh and collision are built from), down through whatever was dug out of it; from inside the ground, the face
    /// over that point. With no height, the column's top. Negative infinity with no ground under it. x and z wrap.
    /// </summary>
    public float Top(double x, double z, float from = float.PositiveInfinity)
    {
        float cx = Wrap(x, Width), cz = Wrap(z, Height);
        // From the height asked, or the undug surface's reach over it: read only when the walk would be long, as it costs more than a step.
        bool capped = float.IsPositiveInfinity(from);
        float y = capped ? Natural(cx, cz) + OverNatural : from;
        for (float climbed = 0f; climbed < MostClimb && Solid(new Vector3(cx, y, cz)); climbed += 1f) y += 1f;
        for (int steps = 0; y > MinChunkY * S; y -= Step, steps++)
        {
            if (!capped && steps == UncappedSteps)
            {
                capped = true;
                y = MathF.Min(y, Natural(cx, cz) + OverNatural);
            }
            if (!Solid(new Vector3(cx, y - Step, cz))) continue;
            float inside = y - Step, outside = y;
            for (int i = 0; i < Halvings; i++)
            {
                float mid = (inside + outside) * 0.5f;
                if (Solid(new Vector3(cx, mid, cz))) inside = mid; else outside = mid;
            }
            return (inside + outside) * 0.5f;
        }
        return float.NegativeInfinity;
    }

    /// <summary>
    /// The highest of the ground's faces at a column as it stands now: what is drawn there and what collides, for what has to stand on it (<see cref="Top"/>, the density's zero, lies up to 20 cm
    /// off them on steep broken ground). Negative infinity with no ground under it. x and z wrap.
    /// </summary>
    public float Face(double x, double z)
    {
        float cx = Wrap(x, Width), cz = Wrap(z, Height);
        return SurfaceColumn.Highest(Store, cx, cz, Natural(cx, cz) + OverNatural, MinChunkY * S, (int)MostClimb) ?? float.NegativeInfinity;
    }

    /// <summary>The same at or under a height, for what is there already, under a rock or in a hollow: down from it, or from inside the ground, the face over it.</summary>
    public float Face(double x, double z, float from)
    {
        float cx = Wrap(x, Width), cz = Wrap(z, Height);
        return SurfaceColumn.Highest(Store, cx, cz, MathF.Min(from, Most(cx, cz) ?? Natural(cx, cz) + OverNatural), MinChunkY * S, Solid(new Vector3(cx, from, cz)) ? (int)MostClimb : 0) ?? float.NegativeInfinity;
    }

    /// <summary>
    /// A height no ground stands over round a column, whatever is dug: the most of the undug surface in its square of the map (<see cref="PlanetTerrainSource.Column"/>), and what a face can stand over
    /// that; null where nobody has read that square. It rests on digging being all that is ever done to the ground: every edit only takes cells away (<see cref="Remove"/>).
    /// </summary>
    public float? Most(double x, double z)
    {
        int cx = (int)Math.Floor((Wrap(x, Width) - 0.5) / S), cz = (int)Math.Floor((Wrap(z, Height) - 0.5) / S);
        return Source.ColumnIfRead(cx, cz)?.Max + OverNatural;
    }

    /// <summary>
    /// The same over a rectangle, for asking it of many columns there: how high the ground can stand anywhere in one of the map's squares (<see cref="Most"/>), and over one column (<see cref="At"/>).
    /// A face over a column lies between the four cells round it, so no higher than the highest of them as they were before any digging; beside a cliff's wall it can stand over them all
    /// (<see cref="OverNatural"/>). A square nobody has read is read when it is asked. x and z wrap.
    /// </summary>
    public readonly struct Bound
    {
        /// <summary>What the density's zero can lie over the cells' own heights on open ground, m: rounding.</summary>
        const float Slack = 0.02f;

        const int P = S + 2; // (a square's heights, and one past it each way)
        readonly PlanetTerrainSource _source;
        readonly PlanetTerrainSource.Column[] _squares;
        readonly int _x, _z, _across;

        internal Bound(PlanetTerrainSource source, float x0, float z0, float x1, float z1, in Bound had)
        {
            _source = source;
            (_x, _z) = (Of(x0), Of(z0));
            _across = Of(x1) - _x + 1;
            int deep = Of(z1) - _z + 1;
            if (had._source == source && (had._x, had._z, had._across, had.Squares) == (_x, _z, _across, _across * deep))
            {
                _squares = had._squares;
                return;
            }
            _squares = new PlanetTerrainSource.Column[_across * deep];
            if (had._source != source) return;
            for (int i = 0; i < had.Squares; i++)
                if (had._x + i % had._across - _x is var x and >= 0 && x < _across && had._z + i / had._across - _z is var z and >= 0 && z < deep) _squares[x + _across * z] = had._squares[i];
        }

        internal static int Of(float v) => (int)MathF.Floor((v - 0.5f) / S);

        /// <summary>One of its squares as it was read, by its place on the world; null where nobody has read it.</summary>
        internal PlanetTerrainSource.Column Known(int x, int z) => (x - _x, z - _z) is var (i, k) && i >= 0 && k >= 0 && i < _across && i + _across * k < Squares && Read(i + _across * k) ? _squares[i + _across * k] : null;

        public int Squares => _squares.Length;

        /// <summary>Which of the squares a column is in.</summary>
        public int Square(float x, float z) => Of(x) - _x + _across * (Of(z) - _z);

        /// <summary>Whether somebody has read that square already.</summary>
        public bool Read(int square) => (_squares[square] ??= _source.ColumnIfRead(_x + square % _across, _z + square / _across)) != null;

        public float Most(int square) => (_squares[square] ??= _source.ColumnAt(_x + square % _across, _z + square / _across)).Max + OverNatural;

        /// <summary>Whether the ground could come up to a height anywhere under a rectangle within it, as far as its squares have been read: a square nobody has read could hold any.</summary>
        public bool Reaches(float x0, float z0, float x1, float z1, float y)
        {
            for (int z = Of(z0) - _z; z <= Of(z1) - _z; z++)
                for (int x = Of(x0) - _x; x <= Of(x1) - _x; x++)
                    if (!Read(x + _across * z) || Most(x + _across * z) >= y) return true;
            return false;
        }

        /// <summary>Reads what nobody has read of its squares under a rectangle within it: so many of them now, and that is left what remains. Whether there were any.</summary>
        public bool ReadSome(float x0, float z0, float x1, float z1, ref int most)
        {
            bool any = false;
            for (int z = Of(z0) - _z; z <= Of(z1) - _z; z++)
                for (int x = Of(x0) - _x; x <= Of(x1) - _x; x++)
                {
                    if (Read(x + _across * z)) continue;
                    any = true;
                    if (most <= 0) return true;
                    Most(x + _across * z);
                    most--;
                }
            return any;
        }

        public float At(float x, float z)
        {
            int sx = Of(x), sz = Of(z), i = sx - _x + _across * (sz - _z), k = (int)MathF.Floor(x - 0.5f) - sx * S + 1 + P * ((int)MathF.Floor(z - 0.5f) - sz * S + 1);
            float[] h = (_squares[i] ??= _source.ColumnAt(sx, sz)).Heights;
            float a = h[k], b = h[k + 1], c = h[k + P], d = h[k + P + 1], high = MathF.Max(MathF.Max(a, b), MathF.Max(c, d));
            return high + (high - MathF.Min(MathF.Min(a, b), MathF.Min(c, d)) > PlanetTerrainSource.WallFrom ? OverNatural : Slack);
        }
    }

    /// <summary>How high the ground can stand over a rectangle of columns (<see cref="Bound"/>).</summary>
    /// <param name="had">One asked for before whose squares are likely the same: what was read for it isn't read again, whoever has forgotten it since.</param>
    public Bound Over(float x0, float z0, float x1, float z1, in Bound had = default) => new(Source, x0, z0, x1, z1, had);

    /// <summary>
    /// Has the ground under a rectangle of <paramref name="over"/> made by a worker for a tick soon to come, all that <see cref="Top"/> walks where nothing is dug, as far as its squares
    /// have been read: at most <paramref name="most"/> chunks of it now, and that is left what remains. Asked each tick for as long as it is wanted (<see cref="BaseCache.Ahead"/>).
    /// </summary>
    public void Ahead(in Bound over, float x0, float z0, float x1, float z1, ref int most)
    {
        for (int z = Bound.Of(z0); z <= Bound.Of(z1); z++)
            for (int x = Bound.Of(x0); x <= Bound.Of(x1); x++)
                if (over.Known(x, z) is { } land)
                    for (int y = (int)MathF.Floor((land.Min - 1f) / S); y <= (int)MathF.Floor((land.Max + OverNatural) / S); y++)
                        if (Store.Base.Ahead(CanonicalChunk(new Int3(x, y, z)), most > 0)) most--;
    }

    /// <summary>
    /// A height the ground of a rectangle is well under, without reading its squares: the most of the undug surface on a lattice over it and a step past it, and what can stand between the lattice's points.
    /// Hundreds of times cheaper than the squares, and tens of metres too high.
    /// </summary>
    public float Rough(float x0, float z0, float x1, float z1)
    {
        const int step = PlanetTerrainSource.ReliefStep;
        float most = float.NegativeInfinity;
        for (float x = MathF.Floor(x0 / step - 1f) * step; x < x1 + 2f * step; x += step)
            for (float z = MathF.Floor(z0 / step - 1f) * step; z < z1 + 2f * step; z += step) most = MathF.Max(most, Source.SurfaceHeight(Wrap(x, Width), Wrap(z, Height), step));
        return most + BetweenPoints;
    }

    /// <summary>How far the ground can stand over the highest of the points of that lattice round it, m: twice the most found on any of five worlds, 19 m on one of mesas (WreckFallTest measures it).</summary>
    public const float BetweenPoints = 40f;

    /// <summary>Whether anything was dug out of the chunk holding a point or the one under it: a quick look before walking its column down.</summary>
    public bool DugNear(Vector3 p)
    {
        Int3 chunk = ChunkStore.ChunkOf(Canonical(Int3.Floor(p)));
        return Store.RemovedMask(chunk) != null || Store.RemovedMask(new Int3(chunk.X, chunk.Y - 1, chunk.Z)) != null;
    }

    /// <summary>What a cell is made of now: air where it was dug.</summary>
    public CellMaterial Material(Int3 cell) => Store.MaterialAt(InFrame(cell) ? cell : Canonical(cell));

    public CellMaterial Material(Vector3 p) => Material(Int3.Floor(p));

    /// <summary>The ground's density at a point now (positive inside, its zero the face it is drawn with), every edit applied.</summary>
    public float Density(Vector3 p) => Store.SampleDensity(InFrame(p));

    /// <summary>Whether a point is in the ground: its density over <paramref name="inside"/> (0, the drawn face).</summary>
    public bool Solid(Vector3 p, float inside = 0f) => Density(p) > inside;

    /// <summary>The first solid cell along a line, and the face it was entered by, from the cells themselves (no collision mesh).</summary>
    public bool Ray(Vector3 from, Vector3 direction, float reach, out GroundHit hit)
    {
        Vector3 at = InFrame(from), shift = at - from;
        if (!Store.Raycast(at, direction, reach, out Int3 cell, out Int3 face, out float distance))
        {
            hit = default;
            return false;
        }
        var back = new Int3((int)MathF.Round(shift.X), 0, (int)MathF.Round(shift.Z));
        hit = new GroundHit(from + Vector3.Normalize(direction) * distance, cell - back, face, distance);
        return true;
    }

    /// <summary>A point in the frame: itself, or past the ghost band, its canonical copy.</summary>
    Vector3 InFrame(Vector3 p) =>
        p.X >= -GhostChunks * S + 1 && p.X < Width + GhostChunks * S - 1 && p.Z >= -GhostChunks * S + 1 && p.Z < Height + GhostChunks * S - 1
            ? p : new Vector3(Wrap(p.X, Width), p.Y, Wrap(p.Z, Height));

    static float Wrap(double v, int span) => (float)(v - span * Math.Floor(v / span));

    public Int3 CanonicalChunk(Int3 chunk) => new(Mod(chunk.X, ChunksX), chunk.Y, Mod(chunk.Z, ChunksZ));

    /// <summary>The cell itself and every copy of it across a seam that lies in the frame (up to four).</summary>
    public void Copies(Int3 cell, List<Int3> into)
    {
        into.Clear();
        Int3 c = Canonical(cell);
        for (int a = -1; a <= 1; a++)
        for (int b = -1; b <= 1; b++)
        {
            var copy = new Int3(c.X + a * Width, c.Y, c.Z + b * Height);
            if (InFrame(copy)) into.Add(copy);
        }
    }

    /// <summary>Offsets (a whole planet width or height, or both) from a box to each of its copies in the frame, itself excluded.</summary>
    IEnumerable<Int3> CopyOffsets(CellBox box)
    {
        for (int a = -1; a <= 1; a++)
        for (int b = -1; b <= 1; b++)
        {
            if (a == 0 && b == 0) continue;
            var offset = new Int3(a * Width, 0, b * Height);
            Int3 min = box.Min + offset, max = box.Max + offset;
            bool overlaps = max.X > -GhostChunks * S && min.X < Width + GhostChunks * S && max.Z > -GhostChunks * S && min.Z < Height + GhostChunks * S;
            if (overlaps) yield return offset;
        }
    }

    // ---- Edits ----------------------------------------------------------------------------

    /// <summary>The Sleeper tool: a small ball of cells around one cell.</summary>
    public PlanetEdit Dig(Int3 center, float radius) =>
        Remove(ChunkStore.SphereCells(center, Math.Clamp(radius, 0f, ChunkStore.MaxToolRadius)), EditKind.Tool);

    /// <summary>Removes specific cells under the tool's rules.</summary>
    public PlanetEdit DigCells(IEnumerable<Int3> cells) => Remove(cells, EditKind.Tool);

    /// <summary>A crash or liftoff: capped like terrain-digging's crater (radius and cell count).</summary>
    public PlanetEdit Crater(Vector3 center, float radius)
    {
        radius = Math.Clamp(radius, 0.5f, ChunkStore.MaxCraterRadius);
        int r = (int)MathF.Ceiling(radius);
        Int3 c = Int3.Floor(center);
        var cells = new List<(float d2, Int3 cell)>();
        for (int y = -r; y <= r; y++)
        for (int z = -r; z <= r; z++)
        for (int x = -r; x <= r; x++)
        {
            var cell = new Int3(c.X + x, c.Y + y, c.Z + z);
            float d2 = Vector3.DistanceSquared(cell.Center, center);
            if (d2 <= radius * radius) cells.Add((d2, cell));
        }
        cells.Sort((a, b) => a.d2 != b.d2 ? a.d2.CompareTo(b.d2) : a.cell.CompareTo(b.cell));
        var list = new List<Int3>(Math.Min(cells.Count, ChunkStore.MaxCraterCells));
        for (int i = 0; i < cells.Count && i < ChunkStore.MaxCraterCells; i++) list.Add(cells[i].cell);
        return Remove(list, EditKind.Crater);
    }

    /// <summary>Whether a cell may be removed: any ground in the world but bedrock (<see cref="ChunkStore.Check(Int3, EditKind)"/>), the same on every copy of it across a seam.</summary>
    public Verdict Check(Int3 cell, EditKind kind) => InFrame(cell) ? Store.Check(cell, kind) : Verdict.OutsideWorld;

    /// <summary>
    /// The ground of a box as it stands on this tick, for a worker to ask: what is dug in it is held as it is now, whatever is dug
    /// after, and <see cref="Still"/> tells whether any of it has been since. Outside the box it reads as generated.
    /// </summary>
    public sealed class AsNow
    {
        readonly Ground _ground;
        readonly List<Int3> _chunks = new();
        readonly Dictionary<Int3, ulong[]> _dug;

        internal AsNow(Ground ground, Vector3 lo, Vector3 hi)
        {
            _ground = ground;
            Int3 a = ChunkStore.ChunkOf(Int3.Floor(lo)), z = ChunkStore.ChunkOf(Int3.Floor(hi));
            for (int y = a.Y; y <= z.Y; y++)
                for (int zz = a.Z; zz <= z.Z; zz++)
                    for (int x = a.X; x <= z.X; x++) _chunks.Add(new Int3(x, y, zz));
            _dug = ground.Store.RemovedNow(_chunks);
        }

        /// <summary>Whether a cell of it may be removed, by the ground's own rule (<see cref="Ground.Check(Int3, EditKind)"/>). Any thread.</summary>
        public Verdict Check(Int3 cell, EditKind kind) => _ground.InFrame(cell) ? _ground.Store.Check(cell, kind, _dug) : Verdict.OutsideWorld;

        /// <summary>
        /// Whether every cell from one to another is air as it was generated, told by how high the ground stands in each column of its chunks: none of them needs asking about. (Off the
        /// frame it can't be told so.) Any thread, one at a time.
        /// </summary>
        public bool Open(Int3 lo, Int3 hi)
        {
            if (!_ground.InFrame(lo) || !_ground.InFrame(hi)) return false;
            Int3 a = ChunkStore.ChunkOf(lo), z = ChunkStore.ChunkOf(hi);
            for (int y = a.Y; y <= z.Y; y++)
                for (int zz = a.Z; zz <= z.Z; zz++)
                    for (int x = a.X; x <= z.X; x++)
                    {
                        var chunk = new Int3(x, y, zz);
                        if (Tops(chunk) is not { } tops) continue;
                        Int3 at = ChunkStore.ChunkOrigin(chunk), from = lo - at, to = hi - at;
                        for (int k = Math.Max(from.Z, 0); k <= Math.Min(to.Z, ChunkStore.LocalMask); k++)
                            for (int i = Math.Max(from.X, 0); i <= Math.Min(to.X, ChunkStore.LocalMask); i++)
                                if (tops[k * ChunkStore.Size + i] > Math.Max(from.Y, 0)) return false;
                    }
            return true;
        }

        readonly Dictionary<Int3, byte[]> _tops = new();

        /// <summary>How many cells up the highest ground in each column of a chunk stands (0: none in it), as generated. Null where the chunk is all air.</summary>
        byte[] Tops(Int3 chunk)
        {
            if (_tops.TryGetValue(chunk, out byte[] tops)) return tops;
            BaseChunk of = _ground.Store.Base.Get(chunk);
            if (of.SolidCount > 0)
            {
                tops = new byte[ChunkStore.Size * ChunkStore.Size];
                for (int i = 0; i < tops.Length; i++)
                    for (int y = ChunkStore.Size; y > 0 && tops[i] == 0; y--)
                        if (of.MaterialAt((y - 1) * tops.Length + i) != CellMaterial.Air) tops[i] = (byte)y;
            }
            return _tops[chunk] = tops;
        }

        /// <summary>Whether nothing has been dug in the box, nor any of it put back, since it was taken (a chunk's dug cells are never changed once made: a dig makes them anew). The world's own thread.</summary>
        public bool Still => _chunks.TrueForAll(c => ReferenceEquals(_ground.Store.RemovedMask(c), _dug.GetValueOrDefault(c)));
    }

    /// <summary>The ground of a box as it stands now (<see cref="AsNow"/>).</summary>
    public AsNow Now(Vector3 lo, Vector3 hi) => new(this, lo, hi);

    PlanetEdit Remove(IEnumerable<Int3> cells, EditKind kind)
    {
        var edit = new PlanetEdit(kind);
        var log = new EditLog();
        var copies = new List<Int3>(4);
        foreach (Int3 cell in cells)
        {
            switch (Check(cell, kind))
            {
                case Verdict.AlreadyAir: edit.AlreadyAir++; continue;
                case Verdict.Bedrock: edit.Bedrock++; continue;
                case Verdict.Anchored: edit.Anchored++; continue;
                case Verdict.OutsideWorld: edit.Outside++; continue;
            }
            if (log.Contains(cell)) continue; // listed twice
            edit.Removed.Add(new RemovedCell(cell, Store.MaterialAt(cell)));
            Copies(cell, copies);
            foreach (Int3 copy in copies) log.Add(copy);
        }
        // The checks are done: write every copy as one diff, which only marks cells removed.
        ApplyReport report = Store.ApplyDiff(log);
        Touch(report.DirtyChunks);
        edit.DirtyChunks.UnionWith(report.DirtyChunks);
        return edit;
    }

    /// <summary>
    /// A structure's volume set into the ground (a base's block, a landed hull's cell): the chunks it changes, which are touched, as an
    /// edit's are, so everything that builds the ground from what stands (the drawing, the collision on the world's ticks) captures them.
    /// </summary>
    public HashSet<Int3> AddVolume(VolumeKey key, StructureVolume volume)
    {
        HashSet<Int3> dirty = Store.AddVolume(key, volume);
        Touch(dirty);
        return dirty;
    }

    /// <summary>
    /// Places a building block (terrain-digging's rules 3 and 4) and gives each of its copies
    /// across a seam the same cleared cells and anchors. Copies get negative ids so they never
    /// collide with real structures, and are saved and audited like any other structure.
    /// </summary>
    public PlaceResult PlaceStructure(CellBox box)
    {
        if (!InFrame(box.Min) || !InFrame(box.Max - Int3.One)) return new PlaceResult { Verdict = PlaceVerdict.OutsideWorld };
        foreach (Int3 offset in CopyOffsets(box))
            foreach (Structure other in Store.Structures)
                if (other.Box.Intersects(new CellBox(box.Min + offset, box.Max + offset)))
                    return new PlaceResult { Verdict = PlaceVerdict.Overlaps };

        PlaceResult result = Store.PlaceStructure(box);
        if (result.Verdict != PlaceVerdict.Placed) return result;
        Touch(result.Cleared.DirtyChunks);
        int copy = 0;
        foreach (Int3 offset in CopyOffsets(box))
        {
            var log = new EditLog();
            foreach (RemovedCell r in result.Cleared.Removed) log.Add(r.Cell + offset);
            ApplyReport report = Store.ApplyDiff(log);
            Touch(report.DirtyChunks);
            result.Cleared.DirtyChunks.UnionWith(report.DirtyChunks);
            Store.RestoreStructure(new Structure(-(result.Structure.Id * 9 + ++copy), new CellBox(box.Min + offset, box.Max + offset)));
        }
        return result;
    }

    // ---- Persistence ----------------------------------------------------------------------

    /// <summary>Atomic, verified save of every edit and structure (copies included), via terrain-digging's save format.</summary>
    public SaveReport Save(string path, ulong sequence) => TerrainSave.Save(Store, path, sequence);

    /// <summary>
    /// Loads and audits a save (falling back to its backup), and only if it passes swaps it in.
    /// Returns the chunks whose meshes changed in <paramref name="dirty"/>.
    /// </summary>
    public LoadResult Load(string path, out HashSet<Int3> dirty)
    {
        dirty = new HashSet<Int3>();
        LoadResult result = TerrainSave.LoadLatest(path, Store.Base);
        if (!result.Ok) return result;
        dirty = Store.ReplaceStateWith(result.Store);
        _touched.Clear();
        // Every edited chunk and its neighbours (which read it as padding) must stay meshed.
        var near = new List<Int3>(27);
        foreach (Int3 chunk in Store.EditedChunks)
        {
            near.Clear();
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                near.Add(new Int3(chunk.X + dx, chunk.Y + dy, chunk.Z + dz));
            Touch(near);
        }
        Touch(dirty);
        return result;
    }

    // ---- Streaming support ----------------------------------------------------------------

    void Touch(IEnumerable<Int3> chunks)
    {
        foreach (Int3 chunk in chunks)
        {
            Int3 c = CanonicalChunk(chunk);
            long key = (long)c.X << 32 | (uint)c.Z;
            if (!_touched.TryGetValue(key, out SortedSet<int> ys)) _touched[key] = ys = new SortedSet<int>();
            ys.Add(c.Y);
        }
    }

    /// <summary>Chunk ys that edits have touched in a column (any copy of it), or null.</summary>
    public SortedSet<int> TouchedYs(int cx, int cz)
    {
        long key = (long)Mod(cx, ChunksX) << 32 | (uint)Mod(cz, ChunksZ);
        return _touched.TryGetValue(key, out SortedSet<int> ys) ? ys : null;
    }

    static int Mod(int v, int m) => (v % m + m) % m;
}
