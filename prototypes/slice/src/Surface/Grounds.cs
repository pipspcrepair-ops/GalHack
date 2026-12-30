using System.Collections.Generic;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using TerrainDigging.Terrain;

namespace Slice.Surface;

/// <summary>
/// A world's diggable bodies (ARCHITECTURE.md 6, Ground; T2.3 slice 3a): every lookup of the ground in a world asks here, and
/// the <see cref="Ground"/> of the body under the point answers, from its seed and its edits, never from the streamed collision.
/// Where no body is under a point (space) the answer says so: no height, air, nothing met. A surface world holds its planet's;
/// an orbit holds none (asteroids join here as bodies of their own).
/// </summary>
public sealed class Grounds
{
    readonly List<Ground> _bodies = new();

    public IReadOnlyList<Ground> Bodies => _bodies;

    public void Add(Ground body) => _bodies.Add(body);

    /// <summary>The body whose ground a frame point is over, or null: none there.</summary>
    public Ground Of(Vector3 p)
    {
        foreach (Ground g in _bodies)
            if (g.Holds(p.ToNumerics())) return g;
        return null;
    }

    Ground Of(float x, float z) => Of(new Vector3(x, 0f, z));

    /// <summary>The undug ground's height at a column (<see cref="Ground.Natural"/>); negative infinity with no ground there.</summary>
    public float Natural(float x, float z) => Of(x, z) is { } g ? g.Natural(x, z) : float.NegativeInfinity;

    /// <summary>A column's point on the undug ground.</summary>
    public Vector3 NaturalAt(float x, float z) => new(x, Natural(x, z), z);

    /// <summary>The top of the ground as it stands at a column, at or under a height (<see cref="Ground.Top"/>); negative infinity with none.</summary>
    public float Top(float x, float z, float from = float.PositiveInfinity) => Of(x, z) is { } g ? g.Top(x, z, from) : float.NegativeInfinity;

    /// <summary>The highest of the ground's faces at a column, as it is drawn and as it collides (<see cref="Ground.Face"/>); negative infinity with none.</summary>
    public float Face(float x, float z) => Of(x, z) is { } g ? g.Face(x, z) : float.NegativeInfinity;

    /// <summary>The same at or under a height (<see cref="Ground.Face(double, double, float)"/>).</summary>
    public float Face(float x, float z, float from) => Of(x, z) is { } g ? g.Face(x, z, from) : float.NegativeInfinity;

    public CellMaterial Material(Vector3 p) => Of(p) is { } g ? g.Material(p.ToNumerics()) : CellMaterial.Air;

    public CellMaterial Material(Int3 cell) => Of(new Vector3(cell.X, cell.Y, cell.Z)) is { } g ? g.Material(cell) : CellMaterial.Air;

    /// <summary>Whether a cell may be removed (<see cref="Ground.Check"/>); already air with no ground there.</summary>
    public Verdict Check(Int3 cell, EditKind kind) => Of(new Vector3(cell.X, cell.Y, cell.Z)) is { } g ? g.Check(cell, kind) : Verdict.AlreadyAir;

    public float Density(Vector3 p) => Of(p) is { } g ? g.Density(p.ToNumerics()) : -ChunkStore.DensityLimit;

    /// <summary>Whether a point is in the ground (<see cref="Ground.Solid"/>).</summary>
    public bool Solid(Vector3 p, float inside = 0f) => Density(p) > inside;

    /// <summary>The first solid cell along a line (<see cref="Ground.Ray"/>).</summary>
    public bool Ray(Vector3 from, Vector3 direction, float reach, out GroundHit hit)
    {
        hit = default;
        return Of(from) is { } g && g.Ray(from.ToNumerics(), direction.ToNumerics(), reach, out hit);
    }
}
