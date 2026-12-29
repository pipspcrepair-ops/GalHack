using System;
using System.Collections.Generic;
using GalHack.Items;
using System.Linq;
using Godot;
using Slice.Items;

namespace Slice.Player;

/// <summary>
/// The first-person hands: a gloved hand holding what is in it low on the right of the view. What it
/// holds is the item's own model from <see cref="ItemModels"/> (the same one its inventory icon is
/// rendered from): the Sleeper tool or a drill, its emitter lit by mode (blue to gather,
/// green to repair), the handheld scanner; a block, a core or a device in hand shows the plain
/// tool, amber; the plating gun's emitter is teal. The mining drill reaches out to lay its head on what it drills (<see cref="Drill"/>). It kicks back on each shot and sways a little as you walk. Shown when a
/// held model, a block, a core or a device is in hand, hidden in a seat or in third person.
/// A gun has both hands really on it, a drawn tool one (<see cref="GunHands"/>). Procedural, no assets.
/// </summary>
public partial class Hands : Node3D
{
    public Game.Game Game;

    /// <summary>The held things' size in the view beside their own.</summary>
    const float RigScale = 0.75f;

    Node3D _rig;
    readonly Dictionary<string, ItemModel> _models = new();
    /// <summary>The bare rig's forearm and glove, and the hands drawn on each gun and drawn tool instead (<see cref="GunHands"/>).</summary>
    readonly List<Node3D> _bare = new();
    readonly Dictionary<ItemModel, Node3D> _onGun = new();
    ItemModel _shown;
    Color _tint;
    bool _shakeHeard;
    float _buzz, _buzzLeft, _buzzTime, _held;

    /// <summary>Shakes from the Sleeper tool's bolts (tests: one a bolt), how strong the shake is now (0 to 1), and the strongest since <see cref="ResetPeaks"/>.</summary>
    public int ToolShakes { get; private set; }
    public float Buzz { get; private set; }
    public float PeakBuzz { get; private set; }
    float _kick, _bob, _strength = 1f, _camKick, _shake, _shakeTime;

    /// <summary>Where the barrel's tip is now, in the world, or null when the hands aren't showing: flashes and bolts begin here, riding the hand and its recoil (of a hand lowered to reload, where it comes back up to: a shell cut short fires at once).</summary>
    public Vector3? BarrelTip => Visible && _shown?.Tip != null ? _shown.Tip.GlobalPosition + _rig.GetParentNode3D().GlobalBasis * (Vector3.Up * Lowered) : null;

    /// <summary>The model in the glove now (tests compare it with the item's icon model), or null when the hands aren't showing.</summary>
    public ItemModel Shown => Visible ? _shown : null;

    /// <summary>The weapon model in the glove now, or null (tests and screenshots).</summary>
    public Slice.Arms.GunModel.Built Gun => Slice.Arms.GunModel.Of(Shown?.Root);

    /// <summary>The same, with a weapon's own camera kick in degrees.</summary>
    public void Recoil(GunFeel feel, float cameraKick)
    {
        Recoil(feel);
        _camKick = cameraKick;
    }

    /// <summary>The camera's tilt now, in radians (zero at rest): for tests.</summary>
    public float CameraTilt { get; private set; }
    public float Kick => _kick;

    /// <summary>The biggest kick and camera tilt since <see cref="ResetPeaks"/> (tests: a tick can fall between drawn frames).</summary>
    public float PeakKick { get; private set; }
    public float PeakTilt { get; private set; }
    public void ResetPeaks() => PeakKick = PeakTilt = PeakBuzz = PeakShake = 0f;

    /// <summary>The Sleeper tool's shake with a bolt: a short tight vibration of the tool in the hand; the view doesn't move.</summary>
    void ToolShake(float strength)
    {
        ToolShakes++;
        _buzz = strength;
        _buzzLeft = Game.Zone.Data.Rules.Tool.Lightning.ShakeSeconds;
    }

    /// <summary>How far the view swings each way at a shake of strength 1, radians.</summary>
    public const float ShakeRadians = 0.012f;

    /// <summary>
    /// A structure's gun shakes the view of whoever is aboard by its kick, the shot's recoil over the structure's mass (owner, 13 Dec:
    /// "proportionate the kick of the weapon and the mass of the structure"): degrees per m/s of kick, up to <see cref="MostShake"/>
    /// degrees. A heavy gun on a light craft shakes hard; on a heavy ship, or a base, it barely does.
    /// </summary>
    public const float ShakePerKick = 0.4f, MostShake = 5f;

    /// <summary>The shake (strength, in <see cref="ShakeRadians"/>) a gun's <paramref name="recoil"/>, N·s, gives on a structure of <paramref name="mass"/> kg.</summary>
    public static float KickShake(float recoil, float mass) =>
        mass > 0f ? MathF.Min(recoil / mass * ShakePerKick, MostShake) * MathF.PI / 180f / ShakeRadians : 0f;

    /// <summary>A camera shake (a gun fired aboard, by the gun; a blast or a stomp near), its strength in <see cref="ShakeRadians"/>; it dies away on its own.</summary>
    public void Shake(float strength)
    {
        _shake = MathF.Max(_shake, strength);
        PeakShake = MathF.Max(PeakShake, strength);
    }

    /// <summary>The hardest shake so far (tests).</summary>
    public float PeakShake { get; private set; }

    /// <summary>The hand's kick back and the camera's tilt for a fresh shot of this kind of fire.</summary>
    public void Recoil(GunFeel feel)
    {
        _kick = 1f;
        _strength = feel.Recoil;
        _camKick = feel.CameraKick;
        if (feel.Shake > 0f) Shake(feel.Shake);
    }

    /// <summary>A blow from somewhere (world frame): the view is knocked away from it, and rights itself.</summary>
    public void Jolt(Vector3 from, float strength)
    {
        Camera3D cam = Game?.Camera;
        if (cam == null) return;
        Vector3 local = cam.GlobalBasis.Inverse() * (from - cam.GlobalPosition);
        _joltRoll = local.X < 0f ? -1f : 1f;
        _joltPitch = local.Z < 0f ? 1f : -0.6f; // from ahead the head goes back; from behind, forward
        _jolt = MathF.Max(_jolt, Math.Clamp(strength, 0.4f, 1f));
        PeakJolt = MathF.Max(PeakJolt, _jolt);
    }

    float _jolt, _joltRoll, _joltPitch;

    /// <summary>The hardest blow felt so far (tests).</summary>
    public float PeakJolt { get; private set; }

    /// <summary>The muzzle's offset in the camera's frame (matches <see cref="SleeperTool.Muzzle"/>).</summary>
    public static readonly Vector3 MuzzleOffset = new(0.17f, -0.15f, -0.55f);

    public override void _Ready()
    {
        _rig = new Node3D { Name = "Rig", Scale = Vector3.One * RigScale, Position = new Vector3(0.05f, -0.03f, 0f) };
        AddChild(_rig);
        var suit = new StandardMaterial3D { AlbedoColor = new Color("e85d04"), Roughness = 0.7f };
        var glove = new StandardMaterial3D { AlbedoColor = new Color("2b2d42"), Roughness = 0.8f };
        // Forearm and glove.
        Add(new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.055f, Height = 0.32f }, suit, new Vector3(0.21f, -0.24f, -0.18f), new Vector3(-75, 8, 0));
        Add(new BoxMesh { Size = new Vector3(0.09f, 0.07f, 0.1f) }, glove, new Vector3(0.185f, -0.19f, -0.33f), Vector3.Zero);
        _shown = Held(PlainTool);
        Visible = false;
    }

    /// <summary>What a block, a core or a device in the hand shows: the plain tool.</summary>
    const string PlainTool = "";

    /// <summary>The model for what is in hand, built the first time it is wanted and kept: the item's own, else the plain tool.</summary>
    ItemModel Held(string key, ItemDef item = null)
    {
        if (_models.TryGetValue(key, out ItemModel model)) return model;
        model = (item != null ? ItemModels.Build(item) : null) ?? HeldTool.Build(null);
        model.Source = ModelSource.Held;
        model.Root.Visible = false;
        _rig.AddChild(model.Root);
        foreach (Node n in Walk(model.Root))
            if (n is MeshInstance3D m) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        if (GunHands.Has(model.Drawing))
        {
            MeshInstance3D hands = GunHands.Build(model.Drawing);
            hands.Transform = model.Root.Transform;
            hands.Visible = false;
            _rig.AddChild(hands);
            _onGun[model] = hands;
        }
        return _models[key] = model;
    }

    /// <summary>Shows or hides a held model with the hands that hold it.</summary>
    void Present(ItemModel model, bool on)
    {
        model.Root.Visible = on;
        if (_onGun.TryGetValue(model, out Node3D hands)) hands.Visible = on;
        else foreach (Node3D n in _bare) n.Visible = on;
    }

    static IEnumerable<Node> Walk(Node n)
    {
        yield return n;
        foreach (Node c in n.GetChildren())
            foreach (Node d in Walk(c)) yield return d;
    }

    void Add(Mesh mesh, Material material, Vector3 at, Vector3 degrees)
    {
        var part = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = at, RotationDegrees = degrees, Visible = false }; // (shown with a model it holds: Present)
        _rig.AddChild(part);
        _bare.Add(part);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var g = Game;
        if (g?.Tool != null && g.Tool.HeldMuzzle == null) g.Tool.HeldMuzzle = () => BarrelTip;
        if (g?.Tool != null && !_shakeHeard)
        {
            _shakeHeard = true;
            g.Tool.Shook += ToolShake; // on the tick its bolt is thrown
        }
        var buzz = g?.Zone?.Data.Rules.Tool.Lightning;
        _buzzLeft = MathF.Max(0f, _buzzLeft - dt);
        _buzzTime += dt;
        // Shaking all the while fire is held, settling quickly once let go (a bolt's jolt with it).
        bool firing = buzz != null && g.Pack?.Hand == HandKind.Tool && g.Tool.Firing && g.Controls.Primary && !g.Menu.IsOpen;
        if (!firing) _buzzLeft = MathF.Min(_buzzLeft, buzz?.SettleSeconds ?? 0f);
        _held = buzz == null ? 0f : Mathf.MoveToward(_held, firing ? buzz.HeldShakeShare : 0f, dt * buzz.HeldShakeShare / buzz.SettleSeconds);
        Buzz = buzz == null ? 0f : _held + (_buzzLeft <= 0f ? 0f : _buzz * _buzzLeft / buzz.ShakeSeconds);
        PeakBuzz = MathF.Max(PeakBuzz, Buzz);
        _kick = Mathf.MoveToward(_kick, 0f, dt / 0.15f);
        _shake = Mathf.MoveToward(_shake, 0f, dt * 4f);
        _jolt = Mathf.MoveToward(_jolt, 0f, dt * 3.5f);
        _shakeTime += dt * 55f;
        TiltCamera();
        HandKind hand = g?.Pack?.Hand ?? HandKind.Empty;
        ItemDef item = null;
        if (g?.Pack?.HandItem is string id) g.Zone?.Data?.Items.TryGet(id, out item);
        bool model = ItemModels.IsHeld(item);
        // (Not while a Husk has your head: its face is all there is to see.)
        bool show = g?.Survivor != null && g.Survivor.Seated == null && !g.ThirdPerson && g.FixedCamera == null && !g.Suit.Dead && g.Local.HeldBy == null
                    && (model || hand is HandKind.Block or HandKind.Core or HandKind.Device or HandKind.Blueprint);
        Visible = show;
        if (!show) return;
        ItemModel now = model ? Held(item.Id, item) : Held(PlainTool);
        if (now != _shown)
        {
            _out = _turnRate = 0f;
            Present(_shown, false);
            _shown = now;
            _tint = default;
        }
        Present(_shown, true);
        Color tint = hand == HandKind.Scanner ? (g.ScanWait > 0 ? new Color("ffb703") : new Color("2ec4b6"))
            : hand == HandKind.Plater ? new Color("2ec4b6") : hand == HandKind.Painter ? GalHack.Structures.Presentation.ChunkMesher.Rgb(g.Builder.Coat.IsLamp ? g.Builder.Coat.Lamp.Value.Color : g.Builder.Coat.Base) : hand != HandKind.Tool ? new Color("ffb703")
            : g.Tool.Mode == ToolMode.Repair ? ShotFx.RepairGreen : ShotFx.LightningBlue;
        if (tint != _tint)
        {
            _tint = tint;
            foreach (ShaderMaterial lens in _shown.Lenses) lens.SetShaderParameter("tint", tint);
        }
        // A gun in hand: its charge rings light by stage, and a reload lowers it with the hand, out of view.
        GalHack.Arms.Gun gun = hand == HandKind.Weapon ? g.Local.Guns.InHand : null;
        if (hand == HandKind.Weapon) Slice.Arms.GunModel.Animate(_shown.Root, gun);
        Lower(gun, now, dt);
        float speed = g.Survivor.Body.OnFloor ? new Vector2(g.Survivor.Body.InParentVelocity.X, g.Survivor.Body.InParentVelocity.Z).Length() : 0f;
        _bob += dt * speed * 1.6f;
        float sway = MathF.Min(speed, 6f) / 6f;
        // A snappy kick: back and up at once, then easing home over about 0.15 s.
        float k = _kick * _kick * _strength;
        _rig.Position = new Vector3(0.05f + MathF.Sin(_bob) * 0.008f * sway, -0.03f + MathF.Abs(MathF.Cos(_bob)) * 0.01f * sway + k * 0.012f, k * 0.06f);
        _rig.Position += Vector3.Down * Lowered;
        _rig.RotationDegrees = new Vector3(k * 7f, 0f, 0f);
        Drill(g.Tool, firing && now.Turning.Count > 0, dt);
        // The Sleeper tool's shake: a tight vibration on three axes at once, dying away.
        if (Buzz > 0f && buzz != null)
        {
            float w = MathF.Tau * buzz.ShakeHz * _buzzTime, a = buzz.ShakeAmplitude * Buzz;
            _rig.Position += new Vector3(MathF.Sin(w), MathF.Sin(w * 1.37f + 1f), 0.5f * MathF.Sin(w * 0.83f + 2f)) * a;
        }
        DrawArm(_out * _out * (3f - 2f * _out), _shoulder);
    }

    // ---- The drills at work ------------------------------------------------------------------------

    /// <summary>How long the mining drill takes out to what it drills and back, s, and how fast its head goes on after rock that has gone from before it, a second; how fast each drill's head turns, radians a second, and how long it takes to come up to that and to stop.</summary>
    const float OutSeconds = 0.12f, FollowRate = 22f, DrillTurns = 15f, WheelTurns = 11f, TurnSeconds = 0.2f;

    /// <summary>
    /// The outside of the drill's head as it turns, from the very mesh drawn: for each lean of the surface to it (none, head on, to a quarter turn) the
    /// point that meets that surface first, as how far off the head's axis it is and how far back from the tip, m in the hand. The head is laid on the rock by it.
    /// </summary>
    (float Off, float Back)[] _rim;
    ItemModel _rimOf;
    const int Leans = 32, Rolls = 12;

    (float Off, float Back)[] RimOf(ItemModel drill)
    {
        if (_rimOf == drill) return _rim;
        var points = new List<(float Off, float Back)>();
        Transform3D rig = _rig.GlobalTransform.AffineInverse();
        var parts = drill.Turning.Select(t => (t.Part, Faces: t.Part.Mesh.GetFaces().Distinct().ToArray())).ToArray();
        for (int k = 0; k < Rolls; k++)
        {
            drill.Spin(k * MathF.Tau / Rolls);
            foreach (var (part, faces) in parts)
            {
                Transform3D way = rig * part.GlobalTransform;
                foreach (Vector3 v in faces)
                {
                    Vector3 p = way * v - HeldTool.TipAt;
                    points.Add((new Vector2(p.X, p.Y).Length(), p.Z));
                }
            }
        }
        drill.Spin(_turned);
        _rimOf = drill;
        return _rim = Enumerable.Range(0, Leans + 1).Select(i =>
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.PI * 0.5f / Leans);
            return points.MaxBy(p => p.Off * sin - p.Back * cos);
        }).ToArray();
    }

    /// <summary>
    /// Held things are drawn small and close to the eye. As the drill goes out to its work it takes on its own size, and the arm with it, which is what they have there; at work nearer
    /// than this, m off the eye, something between, so that it doesn't fill the view.
    /// </summary>
    const float SmallAt = 0.4f, OwnAt = 0.9f;

    float _out, _ahead, _turnRate, _turned;
    Vector3 _shoulder;
    bool _shoulderSet;

    /// <summary>How far out to its work the drill is, 0 to 1, and how fast the head of the tool in hand turns, radians a second (tests).</summary>
    public float ReachedOut => _out;
    public float HeadTurning => _turnRate;

    /// <summary>
    /// The mining drill's head laid on what the tool says it touches (<see cref="SleeperTool.Met"/>), and any drill's head turning while it
    /// works. The point is taken on the view's own middle line, on the surface met there: so it holds as you walk and turn between two ticks.
    /// </summary>
    void Drill(SleeperTool tool, bool works, float dt)
    {
        bool plasma = tool?.ItemId == ToolDrawings.PlasmaDrill;
        _turnRate = Mathf.MoveToward(_turnRate, works ? plasma ? WheelTurns : DrillTurns : 0f, dt * DrillTurns / TurnSeconds);
        if (_turnRate > 0f) _shown.Spin(_turned = (_turned + _turnRate * dt) % (MathF.Tau * 10f)); // (ten turns: the cones' 1.7 to one come round whole)
        Vector3 contact = default, normal = default;
        bool on = works && !plasma && tool.Met is not null;
        if (on)
        {
            SleeperTool.Meeting met = tool.Met.Value;
            Camera3D cam = Game.Camera;
            Transform3D view = cam.GlobalTransform.AffineInverse();
            contact = view * met.Drawn()();
            normal = (view.Basis * met.Normal).Normalized();
            // Where the view's middle line meets the plane it touches, if that is near the point itself (at a glancing look it runs off along the ground).
            float far = normal.Z < -0.2f || normal.Z > 0.2f ? contact.Dot(normal) / -normal.Z : met.Distance;
            if (MathF.Abs(far - met.Distance) > 0.25f) far = met.Distance;
            _ahead = _out <= 0f || far < _ahead ? far : Mathf.Lerp(_ahead, far, 1f - MathF.Exp(-FollowRate * dt)); // back at once, never into it; on after it quickly
            _face = _out <= 0f ? normal : _face.Lerp(normal, 1f - MathF.Exp(-FollowRate * dt)).Normalized();
        }
        _out = Mathf.MoveToward(_out, on ? 1f : 0f, dt / OutSeconds);
        _rig.Scale = Vector3.One * RigScale;
        if (_out <= 0f)
        {
            _shoulderSet = false;
            return;
        }
        contact = new Vector3(0f, 0f, -_ahead);
        float t = _out * _out * (3f - 2f * _out), own = 1f / (HeldTool.InGlove.Basis.Scale.X * RigScale), size = Mathf.Lerp(1f, own, Mathf.SmoothStep(SmallAt, OwnAt, _ahead));
        Vector3 shoulder = ShoulderFor(contact, size / own);
        _shoulder = _shoulderSet ? _shoulder.Lerp(shoulder, 1f - MathF.Exp(-FollowRate * dt)) : shoulder;
        _shoulderSet = true;
        // The head points from the shoulder to the rock, and the first of it to meet the surface lies on the contact.
        (float Off, float Back)[] rim = RimOf(_shown);
        Vector3 tip = contact, way = Vector3.Forward;
        for (int k = 0; k < 3; k++) // (where the tip lies turns the head a little, and the head's turn moves the tip)
        {
            way = (tip - _shoulder).Normalized();
            float cos = Mathf.Clamp(-way.Dot(_face), 0f, 1f), sin = MathF.Sqrt(1f - cos * cos);
            Vector3 side = sin < 1e-3f ? Vector3.Zero : (-_face - way * cos) / sin; // off the axis, toward the rock
            (float off, float back) = rim[Mathf.RoundToInt(MathF.Acos(cos) / (MathF.PI * 0.5f) * Leans)];
            Vector3 meets = side * off - way * back;
            float deep = -meets.Dot(_face);
            // Head on, all of its front lies on the rock and its middle is on the contact; leant, its edge is.
            tip = contact + (_face * deep - (meets + _face * deep) * MathF.Min(1f, sin * 3f)) * (RigScale * size);
        }
        var aim = new Quaternion(Basis.LookingAt(way, MathF.Abs(way.Y) > 0.99f ? Vector3.Back : Vector3.Up));
        Vector3 held = _rig.Transform * HeldTool.TipAt;
        Quaternion turn = new Quaternion(_rig.Basis.Orthonormalized()).Slerp(aim, t);
        float grown = RigScale * Mathf.Lerp(1f, size, t);
        _rig.Transform = new Transform3D(new Basis(turn).Scaled(Vector3.One * grown), held.Lerp(tip, t) - turn * (HeldTool.TipAt * grown));
    }

    Vector3 _face = Vector3.Back;

    /// <summary>How far hand and gun are lowered now, m (0 up in view), for a reload (owner, 24 Dec: "the hand and gun should be lowered off screen for the reload").</summary>
    public float Lowered { get; private set; }

    /// <summary>The hand's way down and its way back up, s, at most, and the share of a short reload each of them may take; and up again when a shot or a swap cuts the reload short.</summary>
    const float LowerSeconds = 0.25f, LowerShare = 0.4f, RaiseSeconds = 0.08f;

    float _low, _drop, _dropFov;
    ItemModel _dropOf;

    /// <summary>
    /// The hand goes down as a reload starts and comes back up so that it is in place as the gun can fire: both inside the
    /// gun's own reload time. A gun loaded round by round stays down until its last. The next thing taken in hand is up at once.
    /// </summary>
    void Lower(GalHack.Arms.Gun gun, ItemModel now, float dt)
    {
        if (now != _dropOf) _low = 0f;
        if (gun is { Reloading: true })
        {
            float way = MathF.Min(LowerSeconds, gun.Def.Reload * LowerShare);
            _low = gun.LastLoad && gun.ReloadLeft <= way ? MathF.Min(_low, gun.ReloadLeft / way) : MathF.Min(1f, _low + dt / way);
        }
        else _low = MathF.Max(0f, _low - dt / RaiseSeconds);
        float fov = Game.Camera.Fov;
        if (now != _dropOf || fov != _dropFov)
        {
            _drop = DropOf(now, fov);
            (_dropOf, _dropFov) = (now, fov);
        }
        Lowered = _drop * _low * _low * (3f - 2f * _low);
    }

    /// <summary>
    /// How far down the hand goes for nothing of it or of what it holds to be left in the view, m: a point leaves the picture's
    /// lower edge as far down as its distance ahead times the edge's slope, so a long barrel goes further than the glove.
    /// </summary>
    float DropOf(ItemModel held, float fov)
    {
        float slope = MathF.Tan(Mathf.DegToRad(fov) * 0.5f), drop = 0f;
        Transform3D view = Game.Camera.GlobalTransform.AffineInverse() * _rig.GetParentNode3D().GlobalTransform * new Transform3D(Basis.FromScale(_rig.Scale), new Vector3(0.05f, -0.03f, 0f));
        Transform3D rig = _rig.GlobalTransform.AffineInverse();
        foreach (Node n in Walk(_rig))
        {
            if (n is not MeshInstance3D { Mesh: not null } m || !m.IsVisibleInTree() || n != held.Root && !held.Root.IsAncestorOf(n) && n.GetParent() != _rig) continue;
            Aabb box = m.Mesh.GetAabb();
            Transform3D at = view * rig * m.GlobalTransform;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = at * box.GetEndpoint(i);
                drop = MathF.Max(drop, p.Y + MathF.Max(0f, -p.Z) * slope);
            }
        }
        return drop + LowerSpare;
    }

    /// <summary>What the walk's sway and a kick still dying away may lift the lowered hand by, m.</summary>
    const float LowerSpare = 0.05f;

    /// <summary>
    /// Tilts the camera a hair after the game has set it for the frame (the game sets it afresh every
    /// frame, so nothing is ever carried over: at rest the aim is exactly what the player aimed).
    /// </summary>
    void TiltCamera()
    {
        Camera3D cam = Game?.Camera;
        if (cam == null) return;
        float up = _kick * _kick * _camKick * Mathf.DegToRad(1f);
        float sx = _shake * ShakeRadians * MathF.Sin(_shakeTime * 1.7f), sy = _shake * ShakeRadians * MathF.Sin(_shakeTime * 2.3f + 1f);
        CameraTilt = up + MathF.Abs(sx) + MathF.Abs(sy);
        PeakKick = MathF.Max(PeakKick, _kick);
        PeakTilt = MathF.Max(PeakTilt, CameraTilt);
        if (_kick <= 0f && _shake <= 0f && _jolt <= 0f) return;
        Transform3D t = cam.GlobalTransform;
        float blow = _jolt * _jolt;
        t.Basis = t.Basis * new Basis(Vector3.Right, up + sx + blow * _joltPitch * 0.07f) * new Basis(Vector3.Up, sy) * new Basis(Vector3.Forward, blow * _joltRoll * 0.09f);
        cam.GlobalTransform = t;
    }
}
