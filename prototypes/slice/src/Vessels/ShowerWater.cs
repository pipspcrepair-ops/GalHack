using GalHack.Structures;
using Godot;
using N = System.Numerics;

namespace Slice.Vessels;

/// <summary>
/// A shower's water while it runs (T7.40): out of its rose and down to its tray, with a little splash and a thin mist there, for <see cref="Runs"/> seconds, then gone.
/// Drawn with its structure, down being the shower's own; nothing of it is there while the shower is off.
/// </summary>
public partial class ShowerWater : Node3D
{
    /// <summary>How long it runs at a use, s.</summary>
    public const float Runs = 2f;

    /// <summary>How fast the water leaves the rose, m/s, and how far it opens out, degrees: it lands well within the stall.</summary>
    const float Speed = 3.5f, Opens = 7f;

    /// <summary>How long a streak of the falling water is drawn, m.</summary>
    const float Streak = 0.2f;

    /// <summary>How far down the water is pulled, m/s².</summary>
    const float Pull = 9.8f;

    /// <summary>The drops' own step, s.</summary>
    const float Step = 1f / 60f;

    /// <summary>The shower's block.</summary>
    public Int3 Cell { get; private set; }

    /// <summary>Water is coming out of the rose.</summary>
    public bool Running => _left > 0f;

    Vessel _of;
    float _left, _falls;
    CpuParticles3D _streams, _splash, _mist;

    /// <summary>The shower anchored at <paramref name="cell"/> runs: from now, if it runs already.</summary>
    public static ShowerWater Run(Vessel v, Int3 cell)
    {
        Structure s = v.Structure;
        if (!s.TryGet(cell, out Block b)) return null;
        string name = $"Shower {cell.X} {cell.Y} {cell.Z}";
        if (v.Drawn.GetNodeOrNull<ShowerWater>(name) is { } on && !on.IsQueuedForDeletion())
        {
            on._left = Runs;
            return on;
        }
        BlockType t = s.TypeOf(b);
        Mat3 turn = Orientations.Matrix(b.Rot);
        // From its back's lower left corner, as its look is drawn.
        N.Vector3 up = turn.Apply(N.Vector3.UnitY), front = turn.Apply(-N.Vector3.UnitZ), across = N.Vector3.Cross(up, front);
        N.Vector3 corner = s.CentreOf(cell, b) - across * (t.Size.X * 0.5f) - up * (t.Size.Y * 0.5f) - front * (t.Size.Z * 0.5f);
        N.Vector3 rose = corner * s.Grid.CellSize + across * Looks.ShowerRoseX + up * Looks.ShowerRoseY + front * Looks.ShowerRoseZ;
        var water = new ShowerWater { Name = name, Cell = cell, _of = v, _left = Runs };
        v.Drawn.AddChild(water);
        water.Transform = new Transform3D(Basis.LookingAt(new Vector3(front.X, front.Y, front.Z), new Vector3(up.X, up.Y, up.Z)), new Vector3(rose.X, rose.Y, rose.Z));
        water.Make();
        return water;
    }

    void Make()
    {
        float drop = Looks.ShowerRoseY - Looks.ShowerTray;
        _falls = (Mathf.Sqrt(Speed * Speed + 2f * Pull * drop) - Speed) / Pull;
        // Stepped by a clock of its own, so a slow picture throws no drop further than a quick one: a streak is gone the step before its foot would go through the tray.
        int steps = 0;
        for (float fell = 0f, by = Speed; ; steps++)
        {
            by += Pull * Step;
            fell += by * Step;
            if (fell + Streak * 0.5f > drop) break;
        }
        var wet = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.9f, 0.97f, 1f, 0.8f), Roughness = 0.1f, MetallicSpecular = 0.8f,
        };
        _streams = Drops("Streams", new BoxMesh { Size = new Vector3(0.012f, Streak, 0.012f), Material = wet }, 420, steps * Step, Looks.ShowerRoseWide);
        (_streams.Direction, _streams.Spread, _streams.InitialVelocityMin, _streams.InitialVelocityMax) = (Vector3.Down, Opens, Speed, Speed);
        // (Up off the tray and gone as the slowest of them comes back to it.)
        const float Leaps = 1f, Wide = 45f;
        float up = Leaps * Mathf.Cos(Mathf.DegToRad(Wide));
        _splash = Drops("Splash", new BoxMesh { Size = Vector3.One * 0.016f, Material = wet }, 160, 2f * up / Pull, Looks.ShowerRoseWide + drop * Mathf.Tan(Mathf.DegToRad(Opens)));
        _splash.Position = Vector3.Down * (drop - 0.02f);
        (_splash.Direction, _splash.Spread, _splash.InitialVelocityMin, _splash.InitialVelocityMax) = (Vector3.Up, Wide, Leaps, 1.5f);
        var soft = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, AlbedoColor = new Color(0.92f, 0.97f, 1f, 0.16f),
            VertexColorUseAsAlbedo = true, Roughness = 1f,
            AlbedoTexture = new GradientTexture2D
            {
                Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
                Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0f) } },
            },
        };
        _mist = Drops("Mist", new QuadMesh { Size = Vector2.One * 0.45f, Material = soft }, 26, 0.9f, 0.12f);
        _mist.Position = Vector3.Down * (drop - 0.4f);
        (_mist.Gravity, _mist.Direction, _mist.Spread, _mist.InitialVelocityMin, _mist.InitialVelocityMax) = (Vector3.Zero, Vector3.Up, 6f, 0.2f, 0.9f);
        _mist.ColorRamp = new Gradient { Offsets = new[] { 0f, 0.3f, 1f }, Colors = new[] { new Color(1f, 1f, 1f, 0f), Colors.White, new Color(1f, 1f, 1f, 0f) } };
    }

    CpuParticles3D Drops(string name, Mesh mesh, int amount, float lives, float wide)
    {
        var drops = new CpuParticles3D
        {
            Name = name, Mesh = mesh, Amount = amount, Lifetime = lives, LocalCoords = true, FixedFps = Mathf.RoundToInt(1f / Step), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = wide, EmissionRingInnerRadius = 0f, EmissionRingHeight = 0f,
            Gravity = Vector3.Down * Pull,
        };
        AddChild(drops);
        return drops;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_of.Structure.TryGet(Cell, out Block b) || !_of.Structure.TypeOf(b).IsShower) { QueueFree(); return; } // (its shower taken away)
        _left -= (float)delta;
        if (_streams.Emitting != Running) _streams.Emitting = _splash.Emitting = _mist.Emitting = Running;
        if (_left < -Mathf.Max(_falls, (float)_mist.Lifetime)) QueueFree(); // the last of it has landed
    }
}
