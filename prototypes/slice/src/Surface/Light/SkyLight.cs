using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GalHack.Physics.Engine;
using Godot;
using PoiGenerator.Gen;
using Slice.Places;
using Slice.Vessels;
using TerrainDigging.Terrain;
using N = System.Numerics;
using PInt3 = PoiGenerator.Gen.Int3;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Surface;

/// <summary>
/// Keeps a <see cref="SkyField"/> round each sleeper on its world: what stands in the way (terrain as dug, the places standing,
/// bases and landed vessels) is gathered on the world's tick and flooded on a worker of the light's own. Creatures see by it from a
/// fixed tick on (<see cref="SeenLead"/>): the sim's light, the same drawn or not and on any machine (ARCHITECTURE.md rule 12). The local
/// sleeper's goes to the shaders as one small 3D texture as soon as it is ready. No tick waits for one: past its tick, creatures go on
/// by the one before and it is counted (<see cref="Late"/>). Each is redone only when something changed: its sleeper moved a few
/// metres, the ground was dug, a door moved, a structure changed.
///
/// <see cref="LightAt"/> is the one answer to "how lit is this spot" (creature senses, tests).
/// </summary>
public partial class SkyLight : Node
{
    public SurfaceZone Zone;

    /// <summary>Drawn: its local sleeper's field goes to the shaders (off in space or parked, it doesn't; the sim's fields go on).</summary>
    public bool Active = true;

    /// <summary>Where the game finds its standing places (set by whoever owns them).</summary>
    public Func<IEnumerable<Place>> Places;

    /// <summary>A field asked for, till creatures see by it.</summary>
    sealed class Asked
    {
        public SkyField Field;
        /// <summary>Its worker's, and how long it took, ms.</summary>
        public Task<double> Job;
        /// <summary>The first tick it may be drawn on, and the tick creatures see by it from.</summary>
        public long DrawnFrom, SeenOn;
        /// <summary>How far the world was moved round while its worker had it, m.</summary>
        public int ShiftX, ShiftZ;
        public bool Done, Drawn, Late;
    }

    /// <summary>One sleeper's fields.</summary>
    sealed class Flood
    {
        public Slice.Player.Sleeper Who;
        /// <summary>What creatures see by, and the newest one done, which the picture has (each null before its first).</summary>
        public SkyField Seen, Drawn;
        /// <summary>Those asked for that creatures don't see by yet, oldest first.</summary>
        public readonly List<Asked> Asked = new();
        /// <summary>
        /// Fields for the next asked for: three in all, one seen by, one done or being done, and one more so that the next can start before
        /// creatures have that. Given back only as creatures take the one after, so when one may start goes by ticks, not by the worker.
        /// </summary>
        public readonly Stack<SkyField> Free = new(new[] { new SkyField(), new SkyField(), new SkyField() });
        /// <summary>The flood's own buffers, its worker's alone (new ones after a run that threw: it left them part used).</summary>
        public DayFlood Day = new();
        /// <summary>The low corner last asked for (null: none was).</summary>
        public (int X, int Y, int Z)? Corner;
        public bool Dirty = true, Door;
        /// <summary>The ticks the last was asked for on, and the last taken by the picture.</summary>
        public long Started = long.MinValue / 2, DrawnOn = long.MinValue / 2;
    }

    /// <summary>The one thread every world's fields are flooded on, first asked first done: on the pool one stood up to 352 ms behind the game's other work before it began (the minimum spec's stand-in, in flight).</summary>
    static readonly GalHack.WorkLine _line = new("Sky light");

    /// <summary>Done on the worker before each field (tests: a worker held up).</summary>
    public Action Held;

    /// <summary>The fields of the sleepers on its world, in the order they came.</summary>
    readonly List<Flood> _floods = new();

    /// <summary>The local sleeper's field as drawn, the newest done (null before the first).</summary>
    public SkyField Field => Zone.Game is { } game && FloodOf(game.Local) is { } mine ? mine.Drawn : null;

    Flood FloodOf(Slice.Player.Sleeper who)
    {
        foreach (Flood f in _floods) if (f.Who == who) return f;
        return null;
    }

    /// <summary>The worker's last run and the upload's last and worst time, ms (tests and the report).</summary>
    public double LastFloodMs { get; private set; }
    public double WorstFloodMs { get; private set; }
    public double LastUploadMs { get; private set; }
    public double WorstUploadMs { get; private set; }
    /// <summary>Fields creatures came to see by, and those not ready on the tick they should have, with the most ticks one was behind it.</summary>
    public int Floods { get; private set; }
    public int Late { get; private set; }
    public int WorstLate { get; private set; }
    /// <summary>Fields sent to the shaders (tests).</summary>
    public int Shown { get; private set; }

    /// <summary>How open the eye is, followed gently: 1 outdoors, 0 in the dark.</summary>
    public float EyeOpen { get; private set; } = 1f;

    const int MoveCells = 6;
    /// <summary>
    /// Ticks: between floods when something changed and when only the sleeper moved, and between looks for a change. While creatures
    /// haven't the last yet the next waits half its lead, so that no change waits longer than that for a field of its own.
    /// </summary>
    const int Spacing = 6, MovingSpacing = 18, Poll = 12;
    /// <summary>Ticks from a field asked for to creatures seeing by it: 400 ms, where the slowest took 174 in flight on the minimum spec's stand-in (.NET counting its 4 cores, the machine quiet, 24 Dec).</summary>
    public const int SeenLead = 24;
    /// <summary>The most a field is set ahead of a sleeper on the move, m, along the ground and up: they stay well inside it if they stop at once.</summary>
    const float MostAhead = SkyField.SizeX / 4, MostUp = SkyField.SizeY / 4;
    /// <summary>The ticks a door's flood is held back from the picture, so the light doesn't run ahead of the leaves, and how long the light then takes to turn, s: the two end within the door's own swing (0.4 s).</summary>
    public const int DoorLead = 9;
    public const float Turn = 0.14f;
    /// <summary>The same in ticks: the picture takes no field while the last still turns.</summary>
    const int Turning = 9;
    const int GroundTexels = 96, GroundCell = 16;

    Task<(float[] Heights, float X, float Z)> _groundJob;
    /// <summary>The shaders' two textures, "sky_a" and "sky_b": the field shown and the one before it, turned from. A new field goes into the older one, and <see cref="_newest"/> says which that now is.</summary>
    readonly ImageTexture3D[] _textures = new ImageTexture3D[2];
    /// <summary>With each of them, which of its cells are air: "sky_air_a" and "sky_air_b".</summary>
    readonly ImageTexture3D[] _air = new ImageTexture3D[2];
    int _newest;
    /// <summary>The newest's low corner, and the other's.</summary>
    Vector3 _at = SkyLit.Nowhere, _wasAt = SkyLit.Nowhere;
    ImageTexture _groundTexture;
    Image _groundImage;
    Vector4 _groundRect;
    readonly Godot.Collections.Array<Image> _layers = new();
    readonly byte[] _layer = new byte[SkyField.SizeX * SkyField.SizeZ * 4];
    readonly Godot.Collections.Array<Image> _airLayers = new();
    readonly byte[] _airLayer = new byte[SkyField.SizeX * SkyField.SizeZ];
    float _turn = 1f;
    bool _nowhere;
    long _key;
    /// <summary>The local sleeper's newest field, still to go to the shaders.</summary>
    SkyField _toShow;
    float _groundX = float.MaxValue, _groundZ;

    /// <summary>Something that stops light changed: the field is redone soon.</summary>
    public void Touch() { foreach (Flood f in _floods) f.Dirty = true; }

    /// <summary>No sleeper's field is asked for, on its way, or done and not yet seen by (tests).</summary>
    public bool Rests => _floods.TrueForAll(f => !f.Dirty && f.Asked.Count == 0);

    /// <summary>A door of a structure standing here began to open or shut: the field is redone at once, for the way it is going.</summary>
    public void DoorMoves() { foreach (Flood f in _floods) f.Dirty = f.Door = true; }

    /// <summary>The focus went round the map by a whole planet: the field goes round with it, so a seam shows nothing.</summary>
    public void Shift(Vector3 by)
    {
        int dx = Mathf.RoundToInt(by.X), dz = Mathf.RoundToInt(by.Z);
        _groundX += by.X;
        _groundZ += by.Z;
        _groundRect += new Vector4(by.X, by.Z, 0f, 0f);
        foreach (Flood f in _floods)
        {
            f.Dirty = true;
            if (f.Corner is var (x, y, z)) f.Corner = (x + dx, y, z + dz);
            if (f.Seen != null) Move(f.Seen, dx, dz);
            foreach (Asked a in f.Asked)
                if (a.Done) Move(a.Field, dx, dz);
                else (a.ShiftX, a.ShiftZ) = (a.ShiftX + dx, a.ShiftZ + dz);
        }
        _at += new Vector3(dx, 0f, dz);
        _wasAt += new Vector3(dx, 0f, dz);
        if (_textures[0] != null && !_nowhere) Place(_at, _groundRect);
    }

    static void Move(SkyField f, int dx, int dz) => (f.MinX, f.MinZ) = (f.MinX + dx, f.MinZ + dz);

    /// <summary>
    /// The world's tick: a field for each sleeper on it, round where their eye will be, asked for when something changed or they moved
    /// (in ticks), drawn once it is done and seen by from its tick on; none for those gone.
    /// </summary>
    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.Arrived || Zone.Game == null) return; // its world not yet arrived (its one readiness signal)
        long tick = Zone.Tick;
        _floods.RemoveAll(f => f.Who.Body?.Zone != Zone);
        foreach (Slice.Player.Sleeper s in Zone.Game.Sleepers)
            if (s.Body?.Zone == Zone && FloodOf(s) == null) _floods.Add(new Flood { Who = s });
        if (_floods.Count == 0) return;
        if (tick % Poll == 0 && ChangeKey() is var key && key != _key)
        {
            _key = key;
            Touch();
        }
        foreach (Flood f in _floods)
        {
            Collect(f);
            Take(f, tick);
            (int x, int y, int z) = Corner(f.Who.Body.WorldEye() + Ahead(f.Who.Body));
            bool moved = f.Corner is not var (wx, wy, wz) || Math.Abs(x - wx) >= MoveCells || Math.Abs(y - wy) >= MoveCells || Math.Abs(z - wz) >= MoveCells;
            int apart = !f.Dirty ? MovingSpacing : f.Asked.Count > 0 ? SeenLead / 2 : Spacing;
            if (f.Free.Count > 0 && (f.Dirty || moved) && tick - f.Started >= apart) Start(f, x, y, z, tick);
        }
    }

    /// <summary>The fields its worker is done with since the last tick; one that threw is told of and asked for again.</summary>
    void Collect(Flood f)
    {
        for (int i = 0; i < f.Asked.Count; i++)
        {
            Asked a = f.Asked[i];
            if (a.Done || !a.Job.IsCompleted) continue;
            if (!a.Job.IsCompletedSuccessfully)
            {
                if (a.Job.IsFaulted) Zone.Fault("the sky light", a.Job.Exception);
                f.Asked.RemoveAt(i--);
                f.Free.Push(a.Field);
                f.Dirty = true;
                continue;
            }
            a.Done = true;
            Move(a.Field, a.ShiftX, a.ShiftZ);
            LastFloodMs = a.Job.Result;
            WorstFloodMs = Math.Max(WorstFloodMs, LastFloodMs);
        }
    }

    /// <summary>The picture takes the newest field done, and creatures those whose tick has come: one not done by then is counted, and they go on by the last till it is.</summary>
    void Take(Flood f, long tick)
    {
        int newest = f.Asked.Count - 1;
        while (newest >= 0 && !(f.Asked[newest].Done && tick >= f.Asked[newest].DrawnFrom)) newest--;
        if (newest >= 0 && !f.Asked[newest].Drawn && tick - f.DrawnOn >= Turning) Draw(f, newest, tick);
        while (f.Asked.Count > 0 && tick >= f.Asked[0].SeenOn)
        {
            Asked a = f.Asked[0];
            if (!a.Done)
            {
                if (!a.Late) Late++;
                a.Late = true;
                return;
            }
            if (a.Late) WorstLate = Math.Max(WorstLate, (int)(tick - a.SeenOn));
            if (!a.Drawn) Draw(f, 0, tick); // (one that came late: the picture lets go of the field given back)
            f.Asked.RemoveAt(0);
            if (f.Seen != null) f.Free.Push(f.Seen);
            f.Seen = a.Field;
            Floods++;
        }
    }

    void Draw(Flood f, int asked, long tick)
    {
        for (int i = 0; i <= asked; i++) f.Asked[i].Drawn = true;
        (f.Drawn, f.DrawnOn) = (f.Asked[asked].Field, tick);
        if (f.Who == Zone.Game.Local) _toShow = f.Drawn;
    }

    /// <summary>How far on a sleeper will be when creatures come to see by a field asked for now, going as they go, m.</summary>
    static Vector3 Ahead(Slice.Player.Survivor who)
    {
        Vector3 on = (who.Seated is Vessel seat ? seat.Body.WorldVelocity.ToGodot() : who.OnBike is { } bike ? bike.Velocity : who.Body.WorldVelocity.ToGodot()) * (SeenLead / 60f);
        return new Vector3(Math.Clamp(on.X, -MostAhead, MostAhead), Math.Clamp(on.Y, -MostUp, MostUp), Math.Clamp(on.Z, -MostAhead, MostAhead));
    }

    public override void _Process(double delta)
    {
        if (!Active)
        {
            if (!_nowhere) Place(SkyLit.Nowhere, new Vector4(SkyLit.Nowhere.X, SkyLit.Nowhere.Z, 1f, 1f));
            _nowhere = true;
            EyeOpen = 1f;
            return;
        }
        if (!Zone.Arrived) return; // its world not yet arrived (its one readiness signal)
        if (_nowhere && _toShow == null) _toShow = Field; // drawn again: its sleeper's field as it stands
        Finish();
        if (_turn < 1f) GalHack.View.Render.Global(this, "sky_turn", _turn = MathF.Min(1f, _turn + (float)delta / Turn));
        Vector3 eye = Zone.Camera?.GlobalPosition ?? Zone.Focus();
        if (_groundJob == null && (MathF.Abs(eye.X - _groundX) > GroundCell * 4 || MathF.Abs(eye.Z - _groundZ) > GroundCell * 4)) StartGround(eye);
        EyeOpen += ((Field is { } drawn && Open(drawn, eye) is { } v ? v : Land(eye)) - EyeOpen) * Math.Clamp((float)delta * 4f, 0f, 1f);
    }

    static (int, int, int) Corner(Vector3 eye) => (
        Mathf.FloorToInt(eye.X) - SkyField.SizeX / 2,
        Mathf.FloorToInt(eye.Y) - SkyField.SizeY / 2,
        Mathf.FloorToInt(eye.Z) - SkyField.SizeZ / 2);

    /// <summary>Thins the haze inside: air you can't see the sky from isn't lit by it. Runs after the sky has set it.</summary>
    public void DimFog(Godot.Environment env)
    {
        float k = Mathf.SmoothStep(0f, 0.2f, EyeOpen);
        env.FogDensity *= k;
        env.FogHeightDensity *= k;
    }

    // ---- What changed ---------------------------------------------------------------------------

    /// <summary>A structure that stands has moved once it is this far from where the light last had it, m, or its axes this far turned (the sine).</summary>
    const float Shifted = 0.5f, Turned = 0.1f;

    /// <summary>Where each standing structure was when the light last had it so, and how often one has been somewhere else.</summary>
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, System.Runtime.CompilerServices.StrongBox<Transform3D>> _stood = new();
    long _shifts;

    /// <summary>A number that moves when a door opens, or a structure changes or stands somewhere else.</summary>
    long ChangeKey()
    {
        long key = 0;
        foreach (Vessel v in Zone.Vessels)
        {
            if (!Stands(v)) continue;
            Transform3D at = GalHack.Physics.Engine.GodotMath.WorldTransformOf(v.Body);
            if (!_stood.TryGetValue(v, out var was)) _stood.Add(v, new(at));
            else if (was.Value.Origin.DistanceSquaredTo(at.Origin) > Shifted * Shifted || was.Value.Basis.X.DistanceSquaredTo(at.Basis.X) > Turned * Turned || was.Value.Basis.Y.DistanceSquaredTo(at.Basis.Y) > Turned * Turned)
            {
                was.Value = at;
                _shifts++;
            }
            key = key * 31 + v.Structure.Openings + 1;
        }
        key = key * 31 + _shifts;
        foreach (Place p in Standing())
            foreach (Place.Door d in p.Doors)
                key = key * 31 + (d.Open > 0.3f ? 1 : 0);
        return key;
    }

    IEnumerable<Place> Standing() => Places?.Invoke() ?? Array.Empty<Place>();

    /// <summary>Stood still in the world: a flying vessel moves faster than the field does, and carries its own dark (<see cref="StructureSky"/>).</summary>
    public static bool Stands(Vessel v) => v.IsBase || v.Body.WorldVelocity.LengthSquared() < 0.25f;

    // ---- The worker -----------------------------------------------------------------------------

    sealed class Snapshot
    {
        public int X, Y, Z;
        public BaseCache Base;
        public PlanetSurface.World.PlanetWorld World;
        public readonly Dictionary<TInt3, ulong[]> Masks = new();
        public readonly List<(BlockGrid Grid, CellMask Occupied, int X, int Y, int Z)> Sites = new();
        public readonly List<(int X, int Y, int Z)> OpenDoors = new();
        public readonly List<(GalHack.Structures.CellMap Cells, Transform3D At)> Structures = new();
    }

    void Start(Flood f, int x, int y, int z, long tick)
    {
        f.Dirty = false;
        f.Started = tick;
        f.Corner = (x, y, z);
        ChunkStore store = Zone.Planet.Terrain.Store;
        var snap = new Snapshot { X = x, Y = y, Z = z, Base = store.Base, World = Zone.Planet };
        for (int cy = y >> ChunkStore.Shift; cy <= (y + SkyField.SizeY - 1) >> ChunkStore.Shift; cy++)
        for (int cz = z >> ChunkStore.Shift; cz <= (z + SkyField.SizeZ - 1) >> ChunkStore.Shift; cz++)
        for (int cx = x >> ChunkStore.Shift; cx <= (x + SkyField.SizeX - 1) >> ChunkStore.Shift; cx++)
        {
            var c = new TInt3(cx, cy, cz);
            if (store.RemovedMask(c) is { } mask) snap.Masks[c] = mask;
        }
        var near = new Vector3(x + SkyField.SizeX / 2, 0f, z + SkyField.SizeZ / 2);
        // (The places standing, stood on the world's ticks: never what the place builder has got to on its worker.)
        foreach (Place p in Standing())
        {
            PlanetSurface.Poi.PoiSite s = p.Site;
            BlockGrid g = s.Built?.Blocks;
            if (g == null) continue;
            Vector3 at = Zone.Planet.NearestCopy(new Vector3(s.Origin.X, s.Origin.Y, s.Origin.Z), near);
            int ox = Mathf.RoundToInt(at.X), oy = s.Origin.Y, oz = Mathf.RoundToInt(at.Z);
            if (ox + g.Max.X < x || ox + g.Min.X >= x + SkyField.SizeX || oz + g.Max.Z < z || oz + g.Min.Z >= z + SkyField.SizeZ) continue;
            snap.Sites.Add((g, s.Layout.Occupied, ox, oy, oz));
        }
        foreach (Place p in Standing())
        {
            Vector3 o = p.GlobalPosition;
            foreach (Place.Door d in p.Doors)
                if (d.Open > 0.3f && d.Cells != null)
                    foreach (PInt3 c in d.Cells) snap.OpenDoors.Add((c.X + Mathf.RoundToInt(o.X), c.Y + Mathf.RoundToInt(o.Y), c.Z + Mathf.RoundToInt(o.Z)));
        }
        foreach (Vessel v in Zone.Vessels)
            if (Stands(v)) snap.Structures.Add((new GalHack.Structures.CellMap(v.Structure), GalHack.Physics.Engine.GodotMath.WorldTransformOf(v.Body)));
        SkyField field = f.Free.Pop();
        Action held = Held;
        // (Never before one asked for ahead of it: it has that one's door in it too.)
        long drawn = Math.Max(tick + (f.Door ? DoorLead : 0), f.Asked.Count > 0 ? f.Asked[^1].DrawnFrom : 0);
        f.Door = false;
        f.Asked.Add(new Asked
        {
            Field = field, DrawnFrom = drawn, SeenOn = tick + SeenLead,
            Job = Zone.Generation.Run(_ => GalHack.Testing.AllocMeter.Measure("sky light", () =>
            {
                held?.Invoke();
                long t = System.Diagnostics.Stopwatch.GetTimestamp();
                Fill(field, snap);
                try { field.Flood(f.Day); }
                catch
                {
                    f.Day = new DayFlood();
                    throw;
                }
                return (System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            }), _line),
        });
    }

    static void Fill(SkyField f, Snapshot s)
    {
        f.Clear(s.X, s.Y, s.Z);
        FillTerrain(f, s);
        FillSites(f, s);
        foreach (var (cells, at) in s.Structures) Mark(f, f.Solid, StructureSky.Stops(cells), at, cells.CellSize);
        foreach (var (x, y, z) in s.OpenDoors)
            if (f.Holds(x, y, z)) f.Solid[SkyField.Index(x - f.MinX, y - f.MinY, z - f.MinZ)] = 0;
        // The land over the grid's top, every few metres: a shaft that deep is dark at the bottom anyway.
        const int Every = 4;
        int top = f.MinY + SkyField.SizeY;
        for (int z = 0; z < SkyField.SizeZ; z += Every)
        for (int x = 0; x < SkyField.SizeX; x += Every)
        {
            if (s.World.Terrain.Natural(f.MinX + x + Every * 0.5, f.MinZ + z + Every * 0.5) <= top + 1f) continue;
            for (int dz = 0; dz < Every; dz++) Array.Fill(f.Roofed, true, (z + dz) * SkyField.SizeX + x, Every);
        }
    }

    static void FillTerrain(SkyField f, Snapshot s)
    {
        int x0 = f.MinX, y0 = f.MinY, z0 = f.MinZ;
        int x1 = x0 + SkyField.SizeX, y1 = y0 + SkyField.SizeY, z1 = z0 + SkyField.SizeZ;
        for (int cy = y0 >> ChunkStore.Shift; cy <= (y1 - 1) >> ChunkStore.Shift; cy++)
        for (int cz = z0 >> ChunkStore.Shift; cz <= (z1 - 1) >> ChunkStore.Shift; cz++)
        for (int cx = x0 >> ChunkStore.Shift; cx <= (x1 - 1) >> ChunkStore.Shift; cx++)
        {
            var c = new TInt3(cx, cy, cz);
            BaseChunk chunk = s.Base.Get(c);
            s.Masks.TryGetValue(c, out ulong[] mask);
            int ox = cx * ChunkStore.Size, oy = cy * ChunkStore.Size, oz = cz * ChunkStore.Size;
            int ax = Math.Max(0, x0 - ox), bx = Math.Min(ChunkStore.Size, x1 - ox);
            int ay = Math.Max(0, y0 - oy), by = Math.Min(ChunkStore.Size, y1 - oy);
            int az = Math.Max(0, z0 - oz), bz = Math.Min(ChunkStore.Size, z1 - oz);
            for (int ly = ay; ly < by; ly++)
            for (int lz = az; lz < bz; lz++)
            for (int lx = ax; lx < bx; lx++)
            {
                int i = lx | (lz << ChunkStore.Shift) | (ly << (2 * ChunkStore.Shift));
                if (chunk.DensityAt(i) <= 0f || (mask != null && (mask[i >> 6] & (1ul << (i & 63))) != 0)) continue;
                f.Solid[SkyField.Index(ox + lx - x0, oy + ly - y0, oz + lz - z0)] = 1;
            }
        }
    }

    /// <summary>Stops light: whole blocks and shut doors. Glass, panes, posts and frames let it by.</summary>
    static bool Stops(in Block b) => b.Type == BlockType.Door
        ? b.Variant != DoorState.Open
        : BlockInfo.IsFullCube(b.Type) && !BlockInfo.IsTransparent(b.Material);

    static void FillSites(SkyField f, Snapshot s)
    {
        int top = f.MinY + SkyField.SizeY;
        foreach (var (g, occupied, ox, oy, oz) in s.Sites)
        {
            int x0 = Math.Max(g.Min.X + ox, f.MinX), x1 = Math.Min(g.Max.X + ox, f.MinX + SkyField.SizeX - 1);
            int y0 = Math.Max(g.Min.Y + oy, f.MinY), y1 = Math.Min(g.Max.Y + oy, top - 1);
            int z0 = Math.Max(g.Min.Z + oz, f.MinZ), z1 = Math.Min(g.Max.Z + oz, f.MinZ + SkyField.SizeZ - 1);
            for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var c = new PInt3(x - ox, y - oy, z - oz);
                Block b = g.Get(c);
                int i = SkyField.Index(x - f.MinX, y - f.MinY, z - f.MinZ);
                if (Stops(b)) f.Solid[i] = 1;
                else if (occupied[c]) f.Solid[i] = 0; // the place's own air: its rooms are what the terrain was cut for
            }
            // A tower taller than the grid: what stands over the grid's top still roofs the columns under it.
            if (g.Max.Y + oy < top) continue;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                for (int y = top; y <= g.Max.Y + oy; y++)
                    if (Stops(g.Get(new PInt3(x - ox, y - oy, z - oz))))
                    {
                        f.Roofed[(z - f.MinZ) * SkyField.SizeX + x - f.MinX] = true;
                        break;
                    }
        }
    }

    /// <summary>Some of a structure's blocks (those that stop light, its open doors), into the metre cells they touch.</summary>
    static void Mark(SkyField f, byte[] cells, IEnumerable<N.Vector3> blocks, Transform3D at, float size)
    {
        int n = Math.Max(1, Mathf.CeilToInt(size * 2f));
        float step = size / n;
        foreach (N.Vector3 b in blocks)
        {
            Vector3 c = at * new Vector3(b.X, b.Y, b.Z);
            if (!f.Holds(Mathf.FloorToInt(c.X), Mathf.FloorToInt(c.Y), Mathf.FloorToInt(c.Z))) continue;
            for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                Vector3 p = at * new Vector3(b.X + (i + 0.5f) * step - size * 0.5f, b.Y + (j + 0.5f) * step - size * 0.5f, b.Z + (k + 0.5f) * step - size * 0.5f);
                int x = Mathf.FloorToInt(p.X), y = Mathf.FloorToInt(p.Y), z = Mathf.FloorToInt(p.Z);
                if (f.Holds(x, y, z)) cells[SkyField.Index(x - f.MinX, y - f.MinY, z - f.MinZ)] = 1;
            }
        }
    }

    void Finish()
    {
        if (_groundJob is { IsCompleted: true } ground)
        {
            _groundJob = null; // (first: one that threw must not stand in the way of the next)
            if (ground.IsFaulted) Zone.Fault("the land under the sky light", ground.Exception);
            else ShowGround(ground.Result.Heights, ground.Result.X, ground.Result.Z);
        }
        if (_toShow == null) return;
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        Show(_toShow);
        _toShow = null;
        Shown++;
        LastUploadMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        WorstUploadMs = Math.Max(WorstUploadMs, LastUploadMs);
    }

    // ---- The shaders' copy ----------------------------------------------------------------------

    /// <summary>
    /// A new field to the shaders. Its two textures stay bound where they are, and their texels change: the new field goes into
    /// the older of the two, and "sky_new" says which that is, so the light turns from the other. A texture parameter set anew
    /// makes the renderer rebind every material that reads it, and every lit material reads these: swapping the two each time
    /// took a frame of 25 to 31 ms in the draw and 35 to 45 ms in the next, every 6 m walked (T4.10). Only the new field is
    /// sent, four bytes a cell (<see cref="SkyField.Shown"/>).
    /// </summary>
    void Show(SkyField f)
    {
        const int W = SkyField.SizeX, H = SkyField.SizeZ, Layer = W * H * 4;
        bool first = _textures[0] == null;
        for (int y = 0; y < SkyField.SizeY; y++)
        {
            Buffer.BlockCopy(f.Shown, y * Layer, _layer, 0, Layer);
            if (_layers.Count <= y) _layers.Add(Image.CreateFromData(W, H, false, Image.Format.Rgba8, _layer));
            else _layers[y].SetData(W, H, false, Image.Format.Rgba8, _layer);
            Buffer.BlockCopy(f.Air, y * W * H, _airLayer, 0, W * H);
            if (_airLayers.Count <= y) _airLayers.Add(Image.CreateFromData(W, H, false, Image.Format.R8, _airLayer));
            else _airLayers[y].SetData(W, H, false, Image.Format.R8, _airLayer);
        }
        var corner = new Vector3(f.MinX, f.MinY, f.MinZ);
        if (first)
        {
            for (int k = 0; k < 2; k++)
            {
                _textures[k] = new ImageTexture3D();
                _textures[k].Create(Image.Format.Rgba8, W, H, SkyField.SizeY, false, _layers);
                _air[k] = new ImageTexture3D();
                _air[k].Create(Image.Format.R8, W, H, SkyField.SizeY, false, _airLayers);
            }
            (_newest, _wasAt) = (0, corner);
        }
        else
        {
            _newest = 1 - _newest;
            _textures[_newest].Update(_layers);
            _air[_newest].Update(_airLayers);
            _wasAt = _at;
        }
        _at = corner;
        // Offered as its world's: the view binds them while it is the world drawn, and again only when another world's were bound
        // (a texture parameter set is costly: above).
        GalHack.View.Render.Global(this, "sky_a", _textures[0].GetRid());
        GalHack.View.Render.Global(this, "sky_b", _textures[1].GetRid());
        GalHack.View.Render.Global(this, "sky_air_a", _air[0].GetRid());
        GalHack.View.Render.Global(this, "sky_air_b", _air[1].GetRid());
        GalHack.View.Render.Global(this, "sky_new", (float)_newest);
        GalHack.View.Render.Global(this, "sky_turn", _turn = _nowhere || first ? 1f : 0f); // (drawn again, it stands as it is)
        _nowhere = false;
        Place(_at, _groundRect);
    }

    /// <summary>Where the newest field sits (or nowhere), the one before it, and the ground's map.</summary>
    void Place(Vector3 field, Vector4 ground)
    {
        GalHack.View.Render.Global(this, _newest == 0 ? "sky_a_min" : "sky_b_min", field);
        GalHack.View.Render.Global(this, _newest == 0 ? "sky_b_min" : "sky_a_min", _wasAt);
        GalHack.View.Render.Global(this, "sky_ground_rect", ground);
    }

    /// <summary>The land under the wider view, low-biased: only what is well under the ground reads as buried.</summary>
    void StartGround(Vector3 eye)
    {
        float x0 = eye.X - GroundTexels * GroundCell / 2f, z0 = eye.Z - GroundTexels * GroundCell / 2f;
        PlanetSurface.World.PlanetWorld w = Zone.Planet;
        _groundX = eye.X;
        _groundZ = eye.Z;
        _groundJob = Task.Run(() => GalHack.Testing.AllocMeter.Measure("sky light ground", () =>
        {
            var heights = new float[GroundTexels * GroundTexels];
            for (int z = 0; z < GroundTexels; z++)
            for (int x = 0; x < GroundTexels; x++)
            {
                double px = x0 + (x + 0.5) * GroundCell, pz = z0 + (z + 0.5) * GroundCell;
                float low = float.MaxValue;
                for (int s = 0; s < 5; s++)
                {
                    double ax = s == 1 ? 8 : s == 2 ? -8 : 0, az = s == 3 ? 8 : s == 4 ? -8 : 0;
                    low = MathF.Min(low, w.Terrain.Natural(px + ax, pz + az));
                }
                heights[z * GroundTexels + x] = low;
            }
            return (heights, x0, z0);
        }));
    }

    void ShowGround(float[] heights, float x0, float z0)
    {
        var bytes = new byte[heights.Length * 4];
        Buffer.BlockCopy(heights, 0, bytes, 0, bytes.Length);
        if (_groundImage == null)
        {
            _groundImage = Image.CreateFromData(GroundTexels, GroundTexels, false, Image.Format.Rf, bytes);
            _groundTexture = ImageTexture.CreateFromImage(_groundImage);
            GalHack.View.Render.Global(this, "sky_ground", _groundTexture.GetRid());
        }
        else
        {
            _groundImage.SetData(GroundTexels, GroundTexels, false, Image.Format.Rf, bytes);
            _groundTexture.Update(_groundImage);
        }
        _groundRect = new Vector4(x0, z0, GroundTexels * GroundCell, GroundTexels * GroundCell);
        if (!_nowhere) GalHack.View.Render.Global(this, "sky_ground_rect", _groundRect);
    }

    // ---- Questions ------------------------------------------------------------------------------

    /// <summary>How open to the sky a point in the world is to creatures, 0 to 1, whatever the hour: from the first sleeper's field that holds it.</summary>
    public float Openness(Vector3 p)
    {
        foreach (Flood f in _floods)
            if (f.Seen != null && Open(f.Seen, p) is { } v) return v;
        return Land(p);
    }

    static float? Open(SkyField f, Vector3 p) => f.At(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z));

    /// <summary>The same past every field: by the land's own height.</summary>
    float Land(Vector3 p)
    {
        PlanetSurface.World.PlanetWorld w = Zone?.Planet;
        return w == null || p.Y >= w.Terrain.Natural(p.X, p.Z) - 4f ? 1f : 0f;
    }

    /// <summary>What open sky is worth as light now: 1 at noon, a little at night.</summary>
    float SkyPower => 0.06f + 0.94f * (Zone?.Sky?.Daylight ?? 1f);

    /// <summary>
    /// How lit a point is, roughly 0 (pitch dark) to 1 (noon in the open): the daylight that reaches
    /// it plus every real light of its world in reach with a clear line to it (lamps, fires, its cabins' lamps), and the head
    /// torch of each sleeper on it from that sleeper's own eye and look (<see cref="Torches"/>), drawn or not (ARCHITECTURE.md
    /// rule 12). Another world's lights never reach it, whatever their coordinates.
    /// For a few calls a frame, no more: it walks each light's line.
    /// </summary>
    public float LightAt(Vector3 p)
    {
        float open = Openness(p);
        float total = open * open * SkyPower;
        Walked = 0;
        if (Zone == null) return total;
        return total + Lit(p, SkyLit.LightsOf(SkyLit.WorldOf(Zone))) + Torches(p);
    }

    /// <summary>How many of its world's lights the last <see cref="LightAt"/> walked.</summary>
    public int Walked { get; private set; }

    /// <summary>The light on a point from the head torches of the sleepers on this world that have theirs on: each a spot at their eye along their look, as the drawn torch is (<see cref="Slice.Game.SliceRules.TorchRules"/>).</summary>
    float Torches(Vector3 p)
    {
        if (Zone.Game == null) return 0f;
        Slice.Game.SliceRules.TorchRules torch = Zone.Data.Rules.Torch;
        float total = 0f, cone = MathF.Cos(Mathf.DegToRad(torch.Angle));
        foreach (Slice.Player.Sleeper s in Zone.Game.Sleepers)
        {
            if (!s.Lamp || s.Body?.Zone != Zone) continue;
            Vector3 at = s.Body.WorldEye();
            float d = at.DistanceTo(p);
            if (d >= torch.Range || d > 0.01f && s.Body.WorldLook().Dot((p - at) / d) < cone || Blocked(p, at)) continue;
            float fall = 1f - d / torch.Range;
            total += torch.Energy * fall * fall;
        }
        return total;
    }

    float Lit(Vector3 p, IReadOnlyCollection<Light3D> lights)
    {
        float total = 0f;
        foreach (Light3D l in lights)
        {
            Walked++;
            if (!IsInstanceValid(l) || !l.IsVisibleInTree()) continue;
            Transform3D place = SkyLit.PlaceOf(l);
            Vector3 at = place.Origin;
            float range = l switch { OmniLight3D o => o.OmniRange, SpotLight3D s => s.SpotRange, _ => 0f };
            float d = at.DistanceTo(p);
            if (d >= range) continue;
            if (l is SpotLight3D spot)
            {
                Vector3 forward = -place.Basis.Z.Normalized();
                if (d > 0.01f && forward.Dot((p - at) / d) < MathF.Cos(Mathf.DegToRad(spot.SpotAngle))) continue;
            }
            if (Blocked(p, at)) continue;
            float fall = 1f - d / range;
            total += l.LightEnergy * fall * fall;
        }
        return total;
    }

    /// <summary>Whether something solid stands between two points (the light's own last metre aside: lamps sit in their walls).</summary>
    bool Blocked(Vector3 a, Vector3 b)
    {
        float d = a.DistanceTo(b);
        for (float t = 0.5f; t < d - 1f; t += 0.5f)
        {
            Vector3 q = a.Lerp(b, t / d);
            int x = Mathf.FloorToInt(q.X), y = Mathf.FloorToInt(q.Y), z = Mathf.FloorToInt(q.Z);
            foreach (Flood f in _floods)
                if (f.Seen != null && f.Seen.IsSolid(x, y, z)) return true;
        }
        return false;
    }
}
