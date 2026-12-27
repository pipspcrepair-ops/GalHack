using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using PlanetSurface.Terrain;
using TerrainDigging.Terrain;
using N = System.Numerics;

namespace Slice.Surface;

/// <summary>
/// The one way the slice changes the ground: the Sleeper tool's digs, weapons' blasts and the physics module's
/// craters, both through <see cref="GalHack.Terrain.Ground"/> (terrain-digging's rules, on every copy of a
/// cell across a seam). Each edit rebuilds the streamed chunks it touched, takes the flora rooted
/// in the ground it took, and wakes and stuck-checks the bodies nearby.
/// </summary>
public sealed class PlanetEdits : ITerrainEditor
{
    public readonly GalHack.Terrain.Ground Terrain;
    readonly TerrainStreamer _streamer;
    readonly PhysicsWorld _world;

    /// <summary>Every edit that removed something, as it happened.</summary>
    public event Action<PlanetEdit> Edited;

    public PlanetEdits(GalHack.Terrain.Ground terrain, TerrainStreamer streamer, PhysicsWorld world)
    {
        Terrain = terrain;
        _streamer = streamer;
        _world = world;
    }

    /// <summary>A crash: the physics world notifies for its own craters.</summary>
    public CraterResult Crater(N.Vector3 center, float radius)
    {
        PlanetEdit edit = Terrain.Crater(center, radius);
        Region changed = Commit(edit, notify: false);
        return new CraterResult(edit.Removed.Count, edit.Bedrock + edit.Outside, changed);
    }

    /// <summary>A weapon's blast: a crater as a crash's (capped the same), and the bodies round it woken.</summary>
    public PlanetEdit Blast(N.Vector3 center, float radius)
    {
        PlanetEdit edit = Terrain.Crater(center, radius);
        Commit(edit, notify: true);
        return edit;
    }

    /// <summary>The Sleeper tool's dig: a small ball of cells around one cell.</summary>
    public PlanetEdit Dig(Int3 center, float radius)
    {
        PlanetEdit edit = Terrain.Dig(center, radius);
        Commit(edit, notify: true);
        return edit;
    }

    /// <summary>
    /// A block of a base reaching into the ground (terrain-digging's rule 4): the cells whose
    /// centres lie inside it are dug like any others (every copy across a seam, logged, bodies
    /// woken), and its volume is registered, with its copies across the seams, so the ground is
    /// drawn and collides flush against its faces. What the volume meets of what grows there, from
    /// its roots in the ground it takes, dug or only clipped, to its top, is felled for good. Harmless to repeat for a standing block.
    /// </summary>
    public PlanetEdit ClearForStructure(VolumeKey key, StructureVolume volume) => ClearForStructure(new[] { (key, volume) });

    /// <summary>Several blocks of one structure at once (a base set down whole, or anchoring), as one edit: one dig, one rebuild.</summary>
    /// <param name="but">Cells left as they are, whoever's middle they lie in.</param>
    public PlanetEdit ClearForStructure(IReadOnlyCollection<(VolumeKey key, StructureVolume volume)> parts, HashSet<Int3> but = null)
    {
        var dirty = new HashSet<Int3>();
        var cells = new List<Int3>();
        foreach (var (key, volume) in parts)
        {
            int copy = 0;
            for (int a = -1; a <= 1; a++)
            for (int b = -1; b <= 1; b++)
            {
                bool self = a == 0 && b == 0;
                StructureVolume v = self ? volume : volume.Offset(new N.Vector3(a * Terrain.Width, 0f, b * Terrain.Height));
                CellBox box = v.CellBounds;
                if (!self && !Terrain.InFrame(box.Min) && !Terrain.InFrame(box.Max - Int3.One)) continue;
                dirty.UnionWith(Terrain.AddVolume(key.AsCopy(self ? 0 : ++copy), v));
            }
            cells.AddRange(volume.CellsInside());
        }
        if (but is { Count: > 0 }) cells.RemoveAll(but.Contains);
        _streamer.MarkDirty(dirty); // the volume changes how the ground near it is drawn and collides, dug or not
        PlanetEdit edit = Terrain.DigCells(cells);
        Commit(edit, notify: true, flora: false);
        var plants = _streamer.Uproot(parts.Select(p => p.volume));
        if (plants.Count > 0) _world.Flora?.Uproot(plants.Select(p => (p.Id, p.Root.ToNumerics())));
        return edit;
    }

    /// <summary>Ground cleared by the same call for nothing that stands in it: let go of at once, it is a dug hole and drawn as one.</summary>
    public void ClearAndLetGo(IEnumerable<StructureVolume> volumes)
    {
        ClearForStructure(volumes.Select((v, i) => (new VolumeKey(Nobody, i, 0, 0), v)).ToList());
        ReleaseStructures(Nobody);
    }

    const int Nobody = int.MinValue;

    /// <summary>A block taken off: the ground it cleared stays cleared, a dug hole now and drawn as one, what stood at its brink gone as beside any dig.</summary>
    public void ReleaseStructure(VolumeKey key)
    {
        if (Terrain.Store.Volumes.TryGetValue(key, out StructureVolume volume)) Release(new[] { volume }, Terrain.Store.RemoveVolume(key));
    }

    /// <summary>What a block, or a cell of a room emptied, holds the ground out of, if it does.</summary>
    public StructureVolume? Held(VolumeKey key) => Terrain.Store.Volumes.TryGetValue(key, out StructureVolume volume) ? volume : null;

    /// <summary>Every block of one structure let go at once (the base taken down).</summary>
    public void ReleaseStructures(int owner)
    {
        var volumes = Terrain.Store.Volumes.Where(v => v.Key.Owner == owner && v.Key.Copy == 0).Select(v => v.Value).ToList();
        Release(volumes, Terrain.Store.RemoveVolumes(owner));
    }

    void Release(IEnumerable<StructureVolume> volumes, HashSet<Int3> dirty)
    {
        _streamer.MarkDirty(dirty);
        _streamer.MarkDug(volumes.SelectMany(v => v.CellsInside()).Where(c => Terrain.Store.IsRemoved(Terrain.Canonical(c))).Select(c => new RemovedCell(c, default)));
    }

    /// <summary>Particular cells under the tool's rules (tests, a cut plant's roots).</summary>
    public PlanetEdit DigCells(IEnumerable<Int3> cells)
    {
        PlanetEdit edit = Terrain.DigCells(cells);
        Commit(edit, notify: true);
        return edit;
    }

    /// <summary><paramref name="flora"/>: what stood on the dug ground or at its brink goes (a structure takes what is rooted in its own volumes instead).</summary>
    Region Commit(PlanetEdit edit, bool notify, bool flora = true)
    {
        if (edit.Removed.Count == 0) return default;
        _streamer.MarkDirty(edit.DirtyChunks);
        if (flora) _streamer.MarkDug(edit.Removed);
        N.Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (RemovedCell r in edit.Removed)
        {
            N.Vector3 c = r.Cell.ToVector();
            min = N.Vector3.Min(min, c);
            max = N.Vector3.Max(max, c + N.Vector3.One);
        }
        var region = new Region(min - N.Vector3.One, max + N.Vector3.One);
        Edited?.Invoke(edit);
        if (notify) _world.NotifyChanged(region);
        return region;
    }
}
