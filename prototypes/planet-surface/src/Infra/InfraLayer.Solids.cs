using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GalHack.Deco;
using GalHack.Deco.Engine;
using Godot;
using Planets.Gen;
using PlanetSurface.Terrain;
using Layers = GalHack.Physics.Layers;

namespace PlanetSurface.Infra;

/// <summary>
/// What of the roads' ruins, wrecks and bridges is solid, on the world's ticks (T1.11: one rule for every streamed solid). Each tick the
/// tiles within the collision's reach of an interest point are asked for, their pieces emitted on a worker as the drawing's are (their
/// collision only: the drawing's cut against the ground is left out), and go live in the world's <see cref="SolidQueue"/>; tiles out of reach go on the tick they leave it.
/// A live tile is one body (its faces, its blocks, each tell's rocks) and a body for each wrecked vehicle, the tool's to take apart.
/// </summary>
public partial class InfraLayer
{
    sealed class SolidTile
    {
        public int Ix, Iz;
        public StaticBody3D Body;
        /// <summary>What can be taken away by itself: each tell's rocks (a shape of the body) and each wrecked vehicle (a body of its own), by id.</summary>
        public readonly Dictionary<long, Node> Parts = new();
        public ulong Hash;
    }

    sealed class TileArrival : SolidQueue.Item
    {
        public InfraLayer Layer;
        public long Key;
        public int Ix, Iz;
        public Task<TileBuilder> Build;
        /// <summary>Left behind: a build no worker has begun isn't done, one under way stops at its next piece.</summary>
        public readonly System.Threading.CancellationTokenSource Off = new();
        protected internal override void CallOff() => Off.Cancel();
        /// <summary>Its solids still to go live, a few a tick: each a shape (with the id that takes it away, or 0), or a wrecked vehicle's body (told as it stands).</summary>
        public Queue<(long Id, int Vertices, Func<Node> Make, Action<StaticBody3D> Stood)> Parts;
        public override bool Apply() => Layer.Arrive(this);
        public override void Failed() => Layer.Lost(this);
        public override Rect2? Ground => new Rect2(Ix * TileSize, Iz * TileSize, TileSize, TileSize); // (its own square of the map, whichever copy of it stands)
        public override string ToString() => $"infra tile {Ix},{Iz}";

        /// <summary>A tile's build takes seconds (a whole 256 m of ruins, under load on the stand-in up to 1.8 s past a column's lead): asked for well ahead, it has the time.</summary>
        public override int Lead => 180;
    }

    /// <summary>The most of a tile's shapes and bodies put live in one tick (a tile of ruins holds hundreds: put in at once, one took 150 ms).</summary>
    const int PartsPerTick = 4;

    /// <summary>The most collision vertices a tick puts live of a tile (a part over it goes in on a tick of its own): a shape's cost goes with its triangles.</summary>
    const int VerticesPerTick = 3 * 1024;

    /// <summary>The most of a tile's own collision vertices (three a triangle) one shape holds.</summary>
    const int FacesPerPart = 3 * 1024;

    readonly Dictionary<long, SolidTile> _solid = new();
    readonly Dictionary<long, TileArrival> _solidComing = new();

    /// <summary>The world the tiles' solids are asked for (ARCHITECTURE.md 1, rule 1): moved on as the solids are cleared.</summary>
    readonly PlanetSurface.World.Generation _solidWorld = new();

    /// <summary>The line its tiles' solids were asked for on.</summary>
    SolidQueue _queue;

    string _worldName = "";
    ulong _worldSeed;

    /// <summary>A fault in the roads' solids (a tile's build), reported once through the one fault path, naming the world and its seed.</summary>
    void Fault(string what, Exception e) => GalHack.Testing.Checks.Fault(_worldName, _worldSeed, what, e);

    /// <summary>A wrecked vehicle's body went live (a game makes it salvageable): its site, its place in the site's plan, its look, its body.</summary>
    public event Action<WreckSite, int, DecoLook, StaticBody3D> WreckSolid;

    const int S = TerrainDigging.Terrain.ChunkStore.Size;

    /// <summary>Whether a tile overlaps the square round a point (frame position) that reaches <paramref name="half"/> each way, the short way round the seams.</summary>
    bool Overlaps(int ix, int iz, Vector3 p, float half) => _grid.Overlaps(ix, iz, p.X, p.Z, half);

    /// <summary>
    /// How far each way round a point its tiles are asked for: its collision's columns and two tiles more, so one is asked for well over
    /// its lead (<see cref="TileArrival.Lead"/>, 3 s) before anything can reach it (512 m: over 7 s at the 70 m/s cap under the crossing).
    /// </summary>
    static float Half(TerrainStreamer.Interest p) => (p.Radius + 1) * S + 2 * TileSize + p.AheadBy;

    /// <summary>The slack past that before a tile goes, so one on the edge of the reach never comes and goes.</summary>
    const float Slack = TileSize / 2;

    /// <summary>
    /// On the world's tick: tiles out of every point's reach (with half a tile of slack) go, those in reach with anything in them are asked
    /// for, and the live ones stand at their copy nearest the first point that reaches them.
    /// </summary>
    public void WantSolids(SolidQueue queue, IReadOnlyList<TerrainStreamer.Interest> points)
    {
        if (_world == null) return;
        _queue = queue;
        Dictionary<long, List<Piece>> pieces = Pieces;
        List<long> gone = null;
        foreach (var (key, t) in _solid) if (!Wanted(t.Ix, t.Iz, points, Slack)) (gone ??= new()).Add(key);
        foreach (var (key, a) in _solidComing) if (!Wanted(a.Ix, a.Iz, points, Slack)) (gone ??= new()).Add(key);
        if (gone != null)
            foreach (long key in gone)
            {
                if (_solid.Remove(key, out SolidTile t)) FreeTile(t);
                if (_solidComing.Remove(key, out TileArrival a)) queue.Drop(a);
            }
        foreach (TerrainStreamer.Interest p in points)
        {
            double cx = Mathx.WrapX(p.At.X, _world.Width), cz = Mathx.Wrap(p.At.Z, _world.Height);
            float half = Half(p);
            for (int j = (int)Math.Floor((cz - half) / TileSize); j <= (int)Math.Floor((cz + half) / TileSize); j++)
            for (int i = (int)Math.Floor((cx - half) / TileSize); i <= (int)Math.Floor((cx + half) / TileSize); i++)
            {
                var (ix, iz) = _grid.Canonical(i, j);
                long key = Key(ix, iz);
                if (_solid.ContainsKey(key) || _solidComing.ContainsKey(key) || !pieces.TryGetValue(key, out var list)) continue;
                var a = new TileArrival { Layer = this, Key = key, Ix = ix, Iz = iz, Of = _solidWorld.Now };
                a.Building = a.Build = Emit(ix, iz, list, cut: false, a.Off.Token);
                _solidComing[key] = a;
                queue.Request(a);
            }
        }
        // Nothing enters a tile before its solids are live (TerrainStreamer.UnderFoot's rule): one under a point's own columns still
        // coming is put live now, all of it, its build waited for.
        foreach (TerrainStreamer.Interest p in points)
        {
            if (p.Still) continue;
            foreach (TileArrival a in new List<TileArrival>(_solidComing.Values))
                if (Overlaps(a.Ix, a.Iz, p.At, 1.5f * S)) queue.Now(a);
        }
        foreach (SolidTile t in _solid.Values) Place(t, points);
    }

    bool Wanted(int ix, int iz, IReadOnlyList<TerrainStreamer.Interest> points, float slack)
    {
        foreach (TerrainStreamer.Interest p in points)
            if (Overlaps(ix, iz, p.At, Half(p) + slack)) return true;
        return false;
    }

    /// <summary>A live tile at its copy nearest the first point that reaches it (written only when it changes: a same-spot write tells every shape under it).</summary>
    void Place(SolidTile t, IReadOnlyList<TerrainStreamer.Interest> points)
    {
        foreach (TerrainStreamer.Interest p in points)
        {
            if (!Overlaps(t.Ix, t.Iz, p.At, Half(p) + Slack)) continue;
            Vector3 at = _grid.Copy(t.Ix, t.Iz, p.At);
            if (t.Body.Position != at) t.Body.Position = at;
            return;
        }
    }

    /// <summary>
    /// A tile's solids go live from its tick, <see cref="PartsPerTick"/> a tick: its body (its own faces) first, then a body a tick holding
    /// its next blocks and tells, each wrecked vehicle a body of its own. What has been taken away stays away. True once all are in.
    /// </summary>
    bool Arrive(TileArrival a)
    {
        if (a.Parts == null)
        {
            TileBuilder b = a.Build.Result;
            var t = new SolidTile { Ix = a.Ix, Iz = a.Iz, Hash = Hash.Of((ulong)a.Ix, a.Iz, b.Collision.Count) };
            t.Body = new StaticBody3D { Name = $"Infra solid {a.Ix},{a.Iz}", CollisionLayer = PlanetSurface.Poi.PoiLayer.PlaceLayer, CollisionMask = 0 };
            a.Parts = new();
            // Its own faces a part to so many triangles (a tile's roads and bridges can be tens of thousands: one shape of them all took 280 ms on the stand-in).
            for (int from = 0; from < b.Collision.Count; from += FacesPerPart)
            {
                List<Vector3> faces = b.Collision.GetRange(from, Math.Min(FacesPerPart, b.Collision.Count - from));
                a.Parts.Enqueue((0, faces.Count, () => new CollisionShape3D { Name = "Faces", Shape = Faces(faces) }, null));
            }
            foreach (var (at, chunk) in b.BlockSolids)
            {
                a.Parts.Enqueue((0, chunk.Collision.Count, () => new CollisionShape3D { Shape = PoiGenerator.MeshBuild.ToShape(chunk), Position = at }, null));
                t.Hash = Hash.Of(t.Hash, chunk.Collision.Count, 0xB10C);
            }
            foreach (TileBuilder part in b.Breakables == null ? new[] { b } : new[] { b, b.Breakables })
                foreach (var (id, list) in part.PartFaces)
                {
                    a.Parts.Enqueue((id, list.Count, () => new CollisionShape3D { Name = $"Part {id}", Shape = Faces(list) }, null));
                    t.Hash = Hash.Of(t.Hash, id, list.Count);
                }
            foreach (var (id, site, index, look, mesh, at) in b.Wrecks)
            {
                a.Parts.Enqueue((id, 36 * mesh.Boxes.Count, () =>
                {
                    var body = new StaticBody3D { Name = $"Wreck {id}", CollisionLayer = Layers.World, CollisionMask = 0, Transform = at };
                    foreach (var (shape, xf) in DecoGodot.ToShapes(mesh)) body.AddChild(new CollisionShape3D { Shape = shape, Transform = xf });
                    return body;
                }, body => WreckSolid?.Invoke(site, index, look, body)));
                t.Hash = Hash.Of(t.Hash, id, 0x3EC5);
            }
            _solid[a.Key] = t;
            AddChild(t.Body);
            return Rest(a, t);
        }
        return Rest(a, _solid[a.Key]);
    }

    /// <summary>A tick's share of a tile's parts into the space, each body whole (a shape added to a body already in the space rebuilds it).</summary>
    bool Rest(TileArrival a, SolidTile t)
    {
        StaticBody3D held = null;
        for (int n = 0, vertices = 0; n < PartsPerTick && vertices < VerticesPerTick && a.Parts.TryPeek(out var next) && (n == 0 || vertices + next.Vertices <= VerticesPerTick); n++)
        {
            var part = a.Parts.Dequeue();
            vertices += part.Vertices;
            if (part.Id != 0 && _world.Felled.Contains(part.Id)) continue;
            Node node = part.Make();
            if (part.Id != 0) t.Parts[part.Id] = node;
            if (node is StaticBody3D wreck)
            {
                t.Body.AddChild(wreck);
                part.Stood(wreck);
                continue;
            }
            (held ??= new StaticBody3D { Name = $"Part body {t.Body.GetChildCount()}", CollisionLayer = PlanetSurface.Poi.PoiLayer.PlaceLayer, CollisionMask = 0 }).AddChild(node);
        }
        if (held != null) t.Body.AddChild(held);
        if (a.Parts.Count > 0) return false;
        _solidComing.Remove(a.Key);
        return true;
    }

    /// <summary>
    /// A tile passed over on its tick (its world gone, or its build faulted: reported): forgotten, so it is asked for again, and any of it
    /// already put live taken out again, so nothing of it is half live.
    /// </summary>
    void Lost(TileArrival a)
    {
        if (!_solidComing.TryGetValue(a.Key, out TileArrival held) || held != a) return;
        _solidComing.Remove(a.Key);
        if (a.Parts != null && _solid.Remove(a.Key, out SolidTile partly)) FreeTile(partly);
        if (a.Error != null && a.Of.Current) Fault($"the solids of infra tile {a.Ix},{a.Iz}", a.Error);
    }

    static ConcavePolygonShape3D Faces(List<Vector3> faces)
    {
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces.ToArray());
        return shape;
    }

    /// <summary>Taken out of the space at once (a node only queued to be freed would stay solid through the rest of the frame's ticks).</summary>
    void FreeTile(SolidTile t)
    {
        RemoveChild(t.Body);
        t.Body.QueueFree();
    }

    /// <summary>
    /// Something of the roads' taken away for good (a broken tell, a vehicle stripped; its id already in the world's felled): its collision
    /// goes on this tick, and its drawing with it.
    /// </summary>
    public void TakeApart(long id)
    {
        foreach (SolidTile t in _solid.Values)
            if (t.Parts.Remove(id, out Node part))
            {
                part.GetParent().RemoveChild(part);
                part.QueueFree();
            }
        foreach (Tile tile in _tiles.Values)
        {
            if (tile.Node == null) continue;
            foreach (Node n in tile.Node.GetChildren())
                if (n is DecoPlanView view && view.HasMeta("wreck"))
                {
                    WreckSite site = _world.Infra.Wrecks[(int)view.GetMeta("wreck")];
                    foreach (DecoNode node in view.Nodes)
                        if (node.Placement != null && WreckId(site, view.Plan.Placements.IndexOf(node.Placement)) == id) node.Visible = false;
                }
        }
    }

    void ClearSolids()
    {
        _solidWorld.Next(); // what is still being built belongs to the world before: passed over on its tick
        foreach (SolidTile t in _solid.Values) FreeTile(t);
        _solid.Clear();
        foreach (TileArrival a in _solidComing.Values) _queue.Drop(a);
        _solidComing.Clear();
    }

    /// <summary>Tiles whose solids are live now, all or in part (tests: each is one body in the space).</summary>
    public int LiveTileCount => _solid.Count;

    /// <summary>Every live tile's solids, in a fixed order, with a hash of them (a test's fingerprint of what collides).</summary>
    public IEnumerable<(string What, ulong Hash)> LiveSolids()
    {
        var keys = new List<long>(_solid.Keys);
        keys.Sort();
        foreach (long key in keys)
        {
            SolidTile t = _solid[key];
            ulong hash = t.Hash;
            foreach (long id in t.Parts.Keys) hash = Hash.Of(hash, id, 1);
            yield return ($"infra {t.Ix},{t.Iz} ({t.Parts.Count} parts)", hash);
        }
    }

}
