using System;
using System.Collections.Generic;
using System.Linq;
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
/// bases and landed vessels, each then lit on its own grid, <see cref="StructureSky"/>) is gathered on the world's tick and flooded on a worker of the light's own. Creatures see by it from a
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
        /// <summary>The flood's own buffers, for the world and for the structures in it, its worker's alone (new ones after a run that threw: it left them part used).</summary>
        public DayFlood Day = new(), Inside = new();
        public readonly Nearby Rock = new();
        /// <summary>The light each structure had in the last field worked out, the worker's alone: one lit from the same again keeps it.</summary>
        public Dictionary<Vessel, StructureSky> Lit = new();
        /// <summary>The low corner last asked for (null: none was), and what stood in that field then (<see cref="ChangeKey"/>).</summary>
        public (int X, int Y, int Z)? Corner;
        public long Key;
        public bool Dirty = true, Door;
        /// <summary>The structures standing in the field last asked for, and where each stood as that was asked: its light was worked out for there (<see cref="Moved"/>).</summary>
        public readonly List<(Vessel Of, Transform3D At)> Stood = new();
        /// <summary>The next is asked for only as a craft is on the move there, and so was the last: what else changes doesn't wait behind that one.</summary>
        public bool Going, Aside;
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
    /// <summary>Told as an upload begins (true) and as it is done, for who times its work apart from the clock's (tests). None in the game.</summary>
    public Action<bool> Uploads { get; set; }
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
    const int GroundTexels = 192, GroundCell = 8;
    /// <summary>How far one goes before the land under the wider view is mapped anew, m.</summary>
    const float GroundStep = 64f;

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
    /// <summary>The light in the structures standing in the field shown, and in the one before it.</summary>
    Dictionary<Vessel, StructureSky> _rooms = new(), _hadRooms = new();
    /// <summary>The local sleeper's newest field, still to go to the shaders.</summary>
    SkyField _toShow;
    float _groundX = float.MaxValue, _groundZ;

    /// <summary>Something that stops light changed: the field is redone soon.</summary>
    public void Touch() { foreach (Flood f in _floods) f.Dirty = true; }

    /// <summary>No sleeper's field is asked for, on its way, done and not yet seen by, or seen by and not yet shown: a late one is both in one tick, and the picture comes with the next frame (tests).</summary>
    public bool Rests => (!Active || _toShow == null) && _floods.TrueForAll(f => !f.Dirty && f.Asked.Count == 0);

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
        if (tick % Poll == 0)
            foreach (Flood f in _floods)
            {
                if (f.Corner is not var (kx, ky, kz)) continue;
                if (ChangeKey(kx, ky, kz) != f.Key) f.Dirty = true;
                else if (!f.Dirty && Moved(f, out bool going) && !(going && f.Asked.Count > 0)) (f.Dirty, f.Going) = (true, going); // (one that turns on the spot would ask at every look: not before the last is seen by)
            }
        foreach (Flood f in _floods)
        {
            Collect(f);
            Take(f, tick);
            (int x, int y, int z) = Corner(f.Who.Body.WorldEye() + Ahead(f.Who.Body));
            bool moved = f.Corner is not var (wx, wy, wz) || Math.Abs(x - wx) >= MoveCells || Math.Abs(y - wy) >= MoveCells || Math.Abs(z - wz) >= MoveCells;
            int apart = !f.Dirty ? MovingSpacing : f.Aside ? 0 : f.Asked.Count > 0 ? SeenLead / 2 : Spacing;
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
        if (_groundJob == null && (MathF.Abs(eye.X - _groundX) > GroundStep || MathF.Abs(eye.Z - _groundZ) > GroundStep)) StartGround(eye);
        EyeOpen += ((Field?.OpenAt(eye) ?? Land(eye)) - EyeOpen) * Math.Clamp((float)delta * 4f, 0f, 1f);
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

    /// <summary>
    /// A number that moves when a door opens or a structure changes, of those standing in a field, or when one comes to stand there or goes:
    /// what is out of the field's reach is no part of its light, and a craft setting off a kilometre away changes nothing in it.
    /// </summary>
    long ChangeKey(int x, int y, int z)
    {
        long key = 0;
        var corner = new Vector3(x, y, z);
        foreach (Vessel v in Zone.Vessels)
            if (Meets(v, corner)) key = key * 31 + v.Structure.LightWays + 1;
        foreach (Place p in Standing())
        {
            if (p.Site.Built?.Blocks is not { } blocks || !Meets(p, blocks, x, z, out _, out _)) continue;
            foreach (Place.Door d in p.Doors)
                key = key * 31 + (d.Open > 0.3f ? 1 : 0);
        }
        return key;
    }

    /// <summary>
    /// Has one that still stands gone from where its light was worked out for? A craft's legs let it down and lift it slower than what counts as flying
    /// (<see cref="Stands"/>), or tip it about its middle. By how far any end of it has gone: at rest, more than a place is ever out by; on its way, half a cell, so that a slow one
    /// asks now and then and not at every look.
    /// </summary>
    static bool Moved(Flood f, out bool going)
    {
        going = false;
        foreach (var (v, was) in f.Stood)
        {
            if (!GodotObject.IsInstanceValid(v.Node) || !Stands(v) || v.Structure.Count == 0) continue; // (gone, or flying: ChangeKey tells)
            Transform3D at = GodotMath.WorldTransformOf(v.Body);
            if (at == was) continue;
            going = v.Body.WorldVelocity.LengthSquared() > 1e-4f || v.Body.WorldAngularVelocity.LengthSquared() > 1e-6f;
            float most = going ? 0.5f : StructureSky.Lean, cell = v.Structure.Grid.CellSize;
            (GalHack.Structures.Int3 lo, GalHack.Structures.Int3 hi) = v.Structure.Bounds();
            for (int i = 0; i < 8; i++)
            {
                Vector3 end = new Vector3((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z) * cell; // (turned about its middle, its ends go the furthest)
                if ((at * end).DistanceSquaredTo(was * end) > most * most) return true;
            }
        }
        return false;
    }

    /// <summary>Does a structure stand with any of its box, a cell or two over, in the field with this corner?</summary>
    static bool Meets(Vessel v, Vector3 corner)
    {
        if (!Stands(v) || v.Structure.Count == 0) return false;
        (GalHack.Structures.Int3 lo, GalHack.Structures.Int3 hi) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize;
        Transform3D at = GodotMath.WorldTransformOf(v.Body);
        at.Origin -= corner;
        Aabb box = at * new Aabb(new Vector3(lo.X - 2, lo.Y - 2, lo.Z - 2) * cell, new Vector3(hi.X - lo.X + 4, hi.Y - lo.Y + 4, hi.Z - lo.Z + 4) * cell);
        return box.Intersects(new Aabb(Vector3.Zero, new Vector3(SkyField.SizeX, SkyField.SizeY, SkyField.SizeZ)));
    }

    /// <summary>Does a place stand over any of the field with this corner, and where (the copy of it the nearest round the map)?</summary>
    bool Meets(Place p, BlockGrid blocks, int x, int z, out int ox, out int oz)
    {
        PlanetSurface.Poi.PoiSite s = p.Site;
        Vector3 at = Zone.Planet.NearestCopy(new Vector3(s.Origin.X, s.Origin.Y, s.Origin.Z), new Vector3(x + SkyField.SizeX / 2, 0f, z + SkyField.SizeZ / 2));
        (ox, oz) = (Mathf.RoundToInt(at.X), Mathf.RoundToInt(at.Z));
        return ox + blocks.Max.X >= x && ox + blocks.Min.X < x + SkyField.SizeX && oz + blocks.Max.Z >= z && oz + blocks.Min.Z < z + SkyField.SizeZ;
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
        /// <summary>The structures standing in reach, and where each stands from the field's corner.</summary>
        public readonly List<(Vessel Of, GalHack.Structures.CellMap Cells, Transform3D At)> Structures = new();
        /// <summary>Where what throws is reported, from any thread.</summary>
        public Action<string, Exception> Fault;
    }

    void Start(Flood f, int x, int y, int z, long tick)
    {
        (f.Dirty, f.Aside, f.Going) = (false, f.Going && !f.Door, false);
        f.Started = tick;
        (f.Corner, f.Key) = ((x, y, z), ChangeKey(x, y, z)); // (as this flood reads it: what moved to have it begun is no change after it)
        ChunkStore store = Zone.Planet.Terrain.Store;
        var snap = new Snapshot { X = x, Y = y, Z = z, Base = store.Base, World = Zone.Planet, Fault = Zone.Fault };
        for (int cy = y >> ChunkStore.Shift; cy <= (y + SkyField.SizeY - 1) >> ChunkStore.Shift; cy++)
        for (int cz = z >> ChunkStore.Shift; cz <= (z + SkyField.SizeZ - 1) >> ChunkStore.Shift; cz++)
        for (int cx = x >> ChunkStore.Shift; cx <= (x + SkyField.SizeX - 1) >> ChunkStore.Shift; cx++)
        {
            var c = new TInt3(cx, cy, cz);
            if (store.RemovedMask(c) is { } mask) snap.Masks[c] = mask;
        }
        // (The places standing, stood on the world's ticks: never what the place builder has got to on its worker.)
        foreach (Place p in Standing())
        {
            PlanetSurface.Poi.PoiSite s = p.Site;
            if (s.Built?.Blocks is { } g && Meets(p, g, x, z, out int ox, out int oz)) snap.Sites.Add((g, s.Layout.Occupied, ox, s.Origin.Y, oz));
        }
        foreach (Place p in Standing())
        {
            Vector3 o = p.GlobalPosition;
            foreach (Place.Door d in p.Doors)
                if (d.Open > 0.3f && d.Cells != null)
                    foreach (PInt3 c in d.Cells) snap.OpenDoors.Add((c.X + Mathf.RoundToInt(o.X), c.Y + Mathf.RoundToInt(o.Y), c.Z + Mathf.RoundToInt(o.Z)));
        }
        var corner = new Vector3(x, y, z);
        f.Stood.Clear();
        foreach (Vessel v in Zone.Vessels)
        {
            if (!Meets(v, corner)) continue;
            Transform3D at = GodotMath.WorldTransformOf(v.Body);
            f.Stood.Add((v, at));
            at.Origin -= corner;
            snap.Structures.Add((v, new GalHack.Structures.CellMap(v.Structure), at));
        }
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
                try
                {
                    Fill(field, snap);
                    field.Flood(f.Day);
                    Inside(f, field, snap);
                }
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
        // The biggest first, so a craft standing in a hangar answers for what is in it.
        s.Structures.Sort((a, b) => Volume(b.Cells).CompareTo(Volume(a.Cells)));
        for (int i = 0; i < s.Structures.Count; i++)
        {
            var (of, cells, at) = s.Structures[i];
            // (One that throws is left out, and has the light it works out by itself: the world's and the others' go on.)
            try
            {
                if (StructureSky.Of(cells, standing: true) is not { } sky)
                {
                    Mark(f, StructureSky.Stops(cells), at, cells.CellSize); // (its box too big for a light of its own)
                    continue;
                }
                sky.Put(f, at, Own(i));
                f.Insides.Add((of, sky, at.AffineInverse()));
            }
            catch (Exception e) { s.Fault($"the daylight in its rooms, {of.Name}", e); }
        }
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

    /// <summary>A structure's number in <see cref="SkyField.Owner"/>, by its place among those standing in the field.</summary>
    static byte Own(int i) => (byte)Math.Min(i + 1, 255);

    static long Volume(GalHack.Structures.CellMap s) => (s.Max.X - s.Min.X + 1L) * (s.Max.Y - s.Min.Y + 1L) * (s.Max.Z - s.Min.Z + 1L);

    /// <summary>A structure's blocks that stop light, into the metre cells they touch: a doorway a block wide is then shut.</summary>
    static void Mark(SkyField f, IEnumerable<N.Vector3> blocks, Transform3D at, float size)
    {
        int n = Math.Max(1, Mathf.CeilToInt(size * 2f));
        float step = size / n;
        foreach (N.Vector3 b in blocks)
            for (int k = 0; k < n; k++)
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                Vector3 p = at * new Vector3(b.X + (i + 0.5f) * step - size * 0.5f, b.Y + (j + 0.5f) * step - size * 0.5f, b.Z + (k + 0.5f) * step - size * 0.5f);
                int x = Mathf.FloorToInt(p.X), y = Mathf.FloorToInt(p.Y), z = Mathf.FloorToInt(p.Z);
                if ((uint)x < SkyField.SizeX && (uint)y < SkyField.SizeY && (uint)z < SkyField.SizeZ) f.Solid[SkyField.Index(x, y, z)] = 1;
            }
    }

    /// <summary>The light in each structure standing in the field, on its own grid from what the field has round it, and that into the field.</summary>
    static void Inside(Flood f, SkyField field, Snapshot s)
    {
        var lit = new Dictionary<Vessel, StructureSky>();
        int n = 0;
        for (int i = 0; i < s.Structures.Count; i++)
        {
            if (n >= field.Insides.Count || field.Insides[n].Of != s.Structures[i].Of) continue; // (left out of it as it was filled)
            var (of, sky, to) = field.Insides[n];
            try
            {
                sky = sky.Flood(new SkyAround(field, f.Day, s.Structures[i].At, Own(i), (x, z) => s.World.Terrain.Natural(x, z), f.Rock), f.Inside, f.Lit.GetValueOrDefault(of));
                field.Insides[n++] = (of, sky, to);
                lit[of] = sky;
            }
            catch (Exception e)
            {
                field.Insides.RemoveAt(n);
                f.Inside = new DayFlood();
                s.Fault($"the daylight in its rooms, {of.Name}", e);
            }
        }
        f.Lit = lit;
        foreach (var (of, sky, _) in field.Insides) sky.Into(field, s.Structures.Find(q => q.Of == of).At);
    }

    /// <summary>
    /// The light in a structure in the field shown, worked out on its own grid, or in the one before while the light still turns from that; null when it is in
    /// neither, and then it has its own to go by. One that sets off so keeps this till the field shown is one without it: that one has its hull's dark in it.
    /// </summary>
    public StructureSky Within(Vessel v) =>
        (Active || Stands(v)) && (_rooms.TryGetValue(v, out StructureSky sky) || _turn < 1f && _hadRooms.TryGetValue(v, out sky)) ? sky : null;

    void Finish()
    {
        if (_groundJob is { IsCompleted: true } ground)
        {
            _groundJob = null; // (first: one that threw must not stand in the way of the next)
            if (ground.IsFaulted) Zone.Fault("the land under the sky light", ground.Exception);
            else ShowGround(ground.Result.Heights, ground.Result.X, ground.Result.Z);
        }
        if (_toShow == null) return;
        if (Uploads != null) Uploads(true);
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        Show(_toShow);
        _toShow = null;
        Shown++;
        LastUploadMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        WorstUploadMs = Math.Max(WorstUploadMs, LastUploadMs);
        if (Uploads != null) Uploads(false);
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
        (_rooms, _hadRooms) = (_hadRooms, _rooms);
        _rooms.Clear();
        foreach (var (of, sky, _) in f.Insides) _rooms[of] = sky;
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

    /// <summary>
    /// The land under the wider view, low-biased: only what is well under the ground reads as buried. Each point has the lowest land from its neighbours on one
    /// side to those on the other, as far as the map reads by it: between a cliff's top and its foot it would else slope, and bury the open ground at the foot.
    /// </summary>
    void StartGround(Vector3 eye)
    {
        // (On whole cells, so the land reads the same by the next map as by this one.)
        float x0 = MathF.Floor(eye.X / GroundCell - GroundTexels / 2f) * GroundCell, z0 = MathF.Floor(eye.Z / GroundCell - GroundTexels / 2f) * GroundCell;
        PlanetSurface.World.PlanetWorld w = Zone.Planet;
        _groundX = eye.X;
        _groundZ = eye.Z;
        _groundJob = Task.Run(() => GalHack.Testing.AllocMeter.Measure("sky light ground", () =>
        {
            const int Side = GroundTexels + 2;
            var land = new float[Side * Side];
            for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
                land[z * Side + x] = w.Terrain.Natural(x0 + (x - 0.5) * GroundCell, z0 + (z - 0.5) * GroundCell);
            var heights = new float[GroundTexels * GroundTexels];
            for (int z = 0; z < GroundTexels; z++)
            for (int x = 0; x < GroundTexels; x++)
            {
                float low = float.MaxValue;
                for (int k = 0; k < 9; k++) low = MathF.Min(low, land[(z + k / 3) * Side + x + k % 3]);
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
            if (f.Seen?.OpenAt(p) is { } v) return v;
        return Land(p);
    }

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
            foreach (Flood f in _floods)
                if (f.Seen != null && f.Seen.Stops(q)) return true;
        }
        return false;
    }
}
