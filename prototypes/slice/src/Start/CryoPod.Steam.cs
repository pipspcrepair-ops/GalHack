using GalHack.Structures;
using Godot;

namespace Slice.Start;

/// <summary>
/// A cryopod's healing, seen (owner, 18 Dec: "while healing, have light blue steam jet in from the sides to indicate healing is
/// occuring"): light blue steam in short jets out of both its flanks' inner faces onto the sleeper standing in it, while it heals them
/// and no longer: at full health, with no power to give or broken, none. Drawn only, and all of it inside the pod.
/// </summary>
public partial class CryoPod
{
    /// <summary>How far up each flank its jets come out, m over the block's bottom: at a sleeper's shins, hips, chest and head.</summary>
    static readonly float[] JetsAt = { 0.45f, 0.9f, 1.35f, 1.75f };

    /// <summary>A puff's reach across from its flank, m, the time it takes, s, and how wide it has grown by then, m.</summary>
    const float JetReach = 0.3f, JetTime = 0.55f, Puff = 0.2f;

    CpuParticles3D[] _steam;
    static QuadMesh _puff;

    /// <summary>It is healing the sleeper standing in it: steam jets from its sides.</summary>
    public bool Steaming => _heals > 0;

    /// <summary>Ticks left of the healing last done: told each tick it heals (<see cref="Heals"/>), its steam stops with it.</summary>
    int _heals;

    /// <summary>It healed the sleeper standing in it this tick (Game.PodHeal).</summary>
    public void Heals() => _heals = 2;

    /// <summary>Its jets this tick: on while it heals; none are made before it first does.</summary>
    void Steam()
    {
        if (_heals > 0) _heals--;
        bool on = Steaming;
        if (_steam == null && !on) return;
        _steam ??= new[] { Jets(-1f), Jets(1f) };
        foreach (CpuParticles3D side in _steam)
            if (side.Emitting != on) side.Emitting = on;
    }

    /// <summary>One flank's jets (pod local: its starboard +x, its front -z), blown in across the pod.</summary>
    CpuParticles3D Jets(float side)
    {
        _puff ??= new QuadMesh
        {
            Size = Vector2.One * Puff,
            Material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, VertexColorUseAsAlbedo = true,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true, ParticlesAnimHFrames = 1, ParticlesAnimVFrames = 1,
                AlbedoTexture = new GradientTexture2D
                {
                    Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
                    Gradient = new Gradient { Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0f) }, Offsets = new[] { 0f, 1f } },
                },
            },
        };
        var grow = new Curve();
        grow.AddPoint(new Vector2(0f, 0.15f));
        grow.AddPoint(new Vector2(1f, 1f));
        var at = new Vector3[JetsAt.Length * 2];
        for (int i = 0; i < at.Length; i++) at[i] = new Vector3(0f, JetsAt[i / 2], i % 2 == 0 ? -0.24f : 0.1f); // before the sleeper and beside them
        var jets = new CpuParticles3D
        {
            Name = side < 0f ? "SteamPort" : "SteamStarboard", Position = new Vector3(side * Looks.CryopodInner, 0f, 0f),
            Emitting = false, Amount = 200, Lifetime = JetTime, LocalCoords = true, Mesh = _puff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Points, EmissionPoints = at,
            Direction = new Vector3(-side, 0f, 0f), Spread = 5f, Gravity = new Vector3(0f, 0.15f, 0f),
            InitialVelocityMin = 0.6f * JetReach / JetTime * 2f, InitialVelocityMax = JetReach / JetTime * 2f, DampingMin = JetReach / (JetTime * JetTime) * 1.6f, DampingMax = JetReach / (JetTime * JetTime) * 2f,
            ScaleAmountMin = 0.7f, ScaleAmountMax = 1f, ScaleAmountCurve = grow,
            ColorRamp = new Gradient { Colors = new[] { new Color(0.35f, 0.75f, 1f, 0.6f), new Color(0.35f, 0.75f, 1f, 0.35f), new Color(0.4f, 0.78f, 1f, 0f) }, Offsets = new[] { 0f, 0.45f, 1f } },
        };
        AddChild(jets);
        return jets;
    }
}
