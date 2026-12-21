using System;
using Godot;

namespace Slice.Vessels;

/// <summary>
/// The shards a shield bubble breaks into when it bursts, shot down or touching another (owner, 21 Dec, on the white flash: "It would be good
/// if it broke into shards"): pieces of its surface fly out from where it stood, spinning, white at first with the bubble's flash, then its
/// pinkish purple, fading out in <see cref="Life"/> seconds. A zone's bursts share one mesh and a fixed pool of <see cref="Most"/> bursts of
/// <see cref="PerBurst"/> shards each; a burst past that takes the oldest one's place. When the last has faded the mesh is freed and nothing
/// runs until the next burst: the cost ends with the shards. Switched off or unpowered, a bubble only fades: it never shards.
/// </summary>
public partial class ShieldShards : Node3D
{
    public const int PerBurst = 36, Most = 8;
    public const float Life = 0.6f;

    static readonly Color White = new(1f, 1f, 1f, 0.9f), Tint = new(0.85f, 0.42f, 0.95f, 0.75f);

    readonly Vector3[] _at = new Vector3[Most * PerBurst], _vel = new Vector3[Most * PerBurst], _axis = new Vector3[Most * PerBurst];
    readonly float[] _spin = new float[Most * PerBurst], _size = new float[Most * PerBurst];
    readonly float[] _age = new float[Most], _angle = new float[Most * PerBurst];
    readonly float[] _buffer = new float[Most * PerBurst * Stride]; // (every shard's transform and colour, handed over in one call a frame)
    const int Stride = 16; // (a 3x4 transform by rows, then its colour)
    readonly Basis[] _turn = new Basis[Most * PerBurst];
    MultiMesh _mesh;
    MultiMeshInstance3D _view;

    /// <summary>Shards in the air now.</summary>
    public int Flying { get; private set; }

    /// <summary>Bursts showing now.</summary>
    public int Bursts { get; private set; }

    /// <summary>Meshes made for shards in this zone, ever: one a run of bursts.</summary>
    public int MeshesMade { get; private set; }

    /// <summary>Its mesh is in the scene now: only while shards are flying.</summary>
    public bool Drawn => _view != null && IsInstanceValid(_view) && !_view.IsQueuedForDeletion();

    /// <summary>How long the last frame's update of every shard took, ms (tests).</summary>
    public double LastUpdateMs { get; private set; }

    public ShieldShards()
    {
        Name = "ShieldShards";
        TopLevel = true; // (its shards are placed in the world's frame)
        for (int i = 0; i < Most; i++) _age[i] = Life;
        SetProcess(false);
    }

    /// <summary>
    /// A bubble bursts: <paramref name="shell"/> is the world transform of its unit sphere as it stood (its size in the scale), and
    /// <paramref name="carried"/> the velocity of the craft it was on, m/s, which its shards keep; <paramref name="seed"/> picks their scatter.
    /// </summary>
    public void Burst(in Transform3D shell, Vector3 carried, uint seed)
    {
        Made();
        int slot = 0;
        for (int i = 1; i < Most; i++)
            if (_age[i] > _age[slot]) slot = i; // (a spent one, or else the oldest)
        _age[slot] = 0f;
        Vector3 scale = shell.Basis.Scale;
        float widest = Mathf.Max(scale.X, Mathf.Max(scale.Y, scale.Z));
        Basis normals = shell.Basis.Inverse().Transposed();
        uint r = seed * 2654435761u + 0x9E3779B9u;
        float next()
        {
            r ^= r << 13;
            r ^= r >> 17;
            r ^= r << 5;
            return (r & 0xFFFFFF) / (float)0x1000000;
        }
        for (int k = 0; k < PerBurst; k++)
        {
            // Spread evenly over the surface (a golden-angle spiral), each nudged a little.
            float y = 1f - 2f * (k + next()) / PerBurst, ring = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), a = k * 2.39996f + next() * 0.6f;
            var unit = new Vector3(ring * Mathf.Cos(a), y, ring * Mathf.Sin(a));
            Vector3 normal = (normals * unit).Normalized();
            int i = slot * PerBurst + k;
            _at[i] = shell * unit;
            _vel[i] = carried + normal * widest * (0.9f + 0.9f * next()) + new Vector3(next() - 0.5f, next() - 0.5f, next() - 0.5f) * widest * 0.4f;
            _axis[i] = new Vector3(next() - 0.5f, next() - 0.5f, next() - 0.5f).Normalized();
            if (!_axis[i].IsNormalized()) _axis[i] = Vector3.Up;
            _spin[i] = 4f + 8f * next();
            _angle[i] = 0f;
            _size[i] = Mathf.Clamp(widest * 0.16f, 0.4f, 3f) * (0.6f + 0.7f * next());
            _turn[i] = new Basis(normal.Cross(Vector3.Up).LengthSquared() > 1e-4f ? normal.Cross(Vector3.Up).Normalized() : Vector3.Right, next() * Mathf.Tau);
        }
    }

    /// <summary>The farthest any shard in the air is from a point now, m (tests).</summary>
    public float Farthest(Vector3 from)
    {
        float most = 0f;
        for (int b = 0; b < Most; b++)
        {
            if (_age[b] >= Life) continue;
            for (int k = 0; k < PerBurst; k++) most = Mathf.Max(most, _at[b * PerBurst + k].DistanceTo(from));
        }
        return most;
    }

    void Made()
    {
        if (_mesh != null) return;
        var tri = new ArrayMesh();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        // A splinter of glass: an uneven thin triangle, seen from both sides.
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[] { new(-0.5f, -0.35f, 0f), new(0.55f, -0.2f, 0f), new(-0.05f, 0.6f, 0f) };
        arrays[(int)Mesh.ArrayType.Normal] = new Vector3[] { Vector3.Back, Vector3.Back, Vector3.Back };
        tri.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = tri, InstanceCount = Most * PerBurst, VisibleInstanceCount = 0 };
        AddChild(_view = new MultiMeshInstance3D
        {
            Name = "Shards",
            Multimesh = _mesh,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled, VertexColorUseAsAlbedo = true, NoDepthTest = false,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off, // (placed every drawn frame, in _Process)
        });
        MeshesMade++;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_mesh == null) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = (float)delta;
        int shown = 0, bursts = 0;
        for (int b = 0; b < Most; b++)
        {
            if (_age[b] >= Life) continue;
            _age[b] = Mathf.Min(Life, _age[b] + dt);
            if (_age[b] >= Life) continue;
            bursts++;
            float t = _age[b] / Life, fade = (1f - t) * (1f - t);
            Color c = White.Lerp(Tint, Mathf.Min(1f, t * 3f));
            c.A *= fade;
            for (int k = 0; k < PerBurst; k++)
            {
                int i = b * PerBurst + k;
                _vel[i] *= Mathf.Exp(-1.5f * dt); // (slowed a little, as if through the bubble's own field)
                _at[i] += _vel[i] * dt;
                _angle[i] += _spin[i] * dt;
                Basis turn = new Basis(_axis[i], _angle[i]) * _turn[i];
                float size = _size[i] * (1f - 0.4f * t);
                int o = shown++ * Stride;
                Span<float> row = _buffer.AsSpan(o, Stride);
                (row[0], row[1], row[2], row[3]) = (turn.Row0.X * size, turn.Row0.Y * size, turn.Row0.Z * size, _at[i].X);
                (row[4], row[5], row[6], row[7]) = (turn.Row1.X * size, turn.Row1.Y * size, turn.Row1.Z * size, _at[i].Y);
                (row[8], row[9], row[10], row[11]) = (turn.Row2.X * size, turn.Row2.Y * size, turn.Row2.Z * size, _at[i].Z);
                (row[12], row[13], row[14], row[15]) = (c.R, c.G, c.B, c.A);
            }
        }
        if (shown > 0) RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _buffer); // (one call for them all, not two a shard)
        _mesh.VisibleInstanceCount = shown;
        (Flying, Bursts) = (shown, bursts);
        if (bursts == 0)
        {
            // All faded: the mesh goes, and nothing runs until the next burst.
            _view.QueueFree();
            (_view, _mesh) = (null, null);
            SetProcess(false);
        }
        LastUpdateMs = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }
}
