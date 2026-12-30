using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Wildlife;

namespace Slice.Player;

/// <summary>What the sleeper's body is doing, for its figure: the walker's own state, read each frame.</summary>
public struct SleeperMotion
{
    /// <summary>Over the ground, m/s, and up (positive) or down, m/s.</summary>
    public float Speed, Climb;
    public bool Grounded, Crouched, Jetting, Swimming, Floating, Ladder;
    /// <summary>On a hover bike's seat; in a vessel's chair.</summary>
    public bool Riding, Seated;
    /// <summary>In a chair: how far its seat stands above the floor the feet rest on, m (the figure's origin is on that floor).</summary>
    public float SeatDrop;
    /// <summary>In a chair: how the body sits on its seat (<see cref="Sitter.SitOn"/>).</summary>
    public SitPose Sit;
    /// <summary>The view's pitch, radians (pointing).</summary>
    public float Pitch;
    /// <summary>What is in the hands, the weapon's row if it is one, and where it is aimed while it is up, in the figure's frame.</summary>
    public HeldSight Holds;
    public GalHack.Arms.WeaponDef Weapon;
    public Vector3 HeldAt;
    /// <summary>How far it is from its middle to what stands before it, m (0: nobody looked), what stands close beside it, and how high a roof is over its feet, m (0: none near).</summary>
    public float Room, Roof;
    public Beside Beside;
}

/// <summary>
/// The sleeper's body as seen from outside: a person of the world, a grown man 1.8 m tall in the orange suit with a pack on his
/// back, drawn by the people's own figure builder on their rig (<see cref="PersonView"/>, <see cref="HumanRig"/>). It is the one
/// body the sleeper has: its corpse and the Husk it becomes are the same figure. It walks, runs, crouches and sits as the
/// townsfolk do; it stands in the inventory's paperdoll, and in third person it turns with the view and moves as the walker does.
/// </summary>
public static class CharacterModel
{
    /// <summary>The sleeper as a person of the world, helmet off: its proportions, and the body it is drawn as everywhere.</summary>
    public static Species Sleeper => _sleeper.Value;

    /// <summary>The sleeper with its helmet on.</summary>
    static Species Helmeted => _helmeted.Value;

    /// <summary>The sleeper's body left lying where it died, as wildlife keeps a body: the same person, the helmet on it or not as it was.</summary>
    public static Species Corpse(bool helmet)
    {
        Species from = helmet ? Helmeted : Sleeper, s = from.Copy();
        s.Figure = from.Figure.Clone();
        return s;
    }

    static readonly Lazy<Species> _sleeper = new(() => Suited(false)), _helmeted = new(() => Suited(true));

    static Species Suited(bool helmet)
    {
        var f = new Figure
        {
            Sex = Sex.Male, Stage = LifeStage.Adult, Age = 35f, Role = PersonRole.Worker, Folk = new Folk(),
            Height = 1.8f, Build = 0.5f, Padding = 1.15f, Dress = "suit",
            Skin = new Color("c99a74"), Hair = new Color("3a2a1e"), Cloth = new Color("e85d04"), Trim = new Color("ece3c8"),
            Leather = new Color("2b2d42"), Metal = new Color("ece3c8"), AnyWeapon = true,
        };
        f.Wear.Add("backpack");
        if (helmet) f.Wear.Add("suit_helmet");
        f.Measure();
        var s = new Species { Id = "sleeper", Seed = 1, Plan = BodyPlan.Walker, Form = "person", Rig = RigKind.Humanoid, Figure = f, Name = "human", CommonName = "sleeper" };
        foreach (string slot in FaunaTables.Slots) s.Parts[slot] = "none";
        s.Body.Size = f.Torso;
        s.Body.Width = f.ShoulderW * 2f;
        s.Body.Height = f.Torso;
        s.Body.LegLength = f.LegLength;
        s.Body.HeadSize = f.HeadRadius / 0.6f;
        s.Body.NeckLength = f.Neck;
        s.Body.Legs = 2;
        s.Colors.Base = f.Skin;
        s.Colors.Accent = f.Cloth;
        s.Stats.MaxHealth = 100f;
        s.Stats.Radius = 0.35f;
        s.Drops.Meat = (int)MathF.Round(f.Mass / 14f); // a body, to whatever eats the dead
        return s;
    }

    /// <summary>One built figure: the rig it is posed on, the body drawn from it, and how it is moving.</summary>
    sealed class Body
    {
        public HumanRig Rig;
        public PersonView View;
        public bool Helmet, Own;
        public float Walked, Crouch, Seat, Air, Flown, Clock;
        /// <summary>What it holds (null: nothing), by which item, as which weapon; how far that is up, 0 to 1, and what it was last aimed at.</summary>
        public HeldModel Held;
        public string Item;
        public GalHack.Arms.WeaponDef Weapon;
        public float Up;
        public Vector3 Aim;
    }

    static readonly ConditionalWeakTable<Node3D, Body> Bodies = new();

    /// <summary>
    /// A sleeper's figure, its feet at its origin and -Z ahead, helmet off until <see cref="SetHelmet"/> puts it on. <paramref name="own"/>:
    /// this machine's own sleeper, drawn on the layers its first-person view leaves out; anyone else's is drawn as everything is.
    /// </summary>
    public static Node3D Build(bool own = true)
    {
        var root = new Node3D { Name = "Sleeper" };
        var b = new Body { Own = own };
        Bodies.AddOrUpdate(root, b);
        Dress(root, b, false);
        // Standing at rest until it is driven.
        Drive(root, new SleeperMotion { Grounded = true }, null, 99f, 0f);
        return root;
    }

    /// <summary>
    /// Draws the figure's body, helmet on or off, piece by piece on the layers the first-person view leaves out (the head on its
    /// own); the pose it had is kept.
    /// </summary>
    static void Dress(Node3D root, Body b, bool helmet)
    {
        var rig = new HumanRig(helmet ? Helmeted : Sleeper);
        if (b.Rig != null && b.Rig.Pose.Length == rig.Pose.Length) Array.Copy(b.Rig.Pose, rig.Pose, rig.Pose.Length);
        Transform3D held = b.Held?.Holder.Transform ?? default;
        b.View?.Free(); // (and what it held with it)
        (b.Rig, b.Helmet) = (rig, helmet);
        b.View = new PersonView { Name = "Drawn" };
        root.AddChild(b.View);
        b.View.Build(rig, byPiece: true);
        int head = rig.Layout.Pieces.FindIndex(p => p.Name == "head");
        for (int i = 0; i < rig.Layout.Pieces.Count && b.Own; i++)
            if (b.View.Part(i) is MeshInstance3D part) part.Layers = 1u << ((i == head ? HeadLayer : BodyLayer) - 1);
        // (Drawn anew, it still holds what it held.)
        (string item, b.Item, b.Held) = (b.Item, null, null);
        Take(b, item, b.Weapon);
        if (b.Held != null) b.Held.Holder.Transform = held;
        b.View.Sync();
    }

    /// <summary>
    /// Puts this in the figure's hand instead of what it held (null: nothing). Its model is hung once, on the body as it is, which draws
    /// nothing anew; every frame after only moves it.
    /// </summary>
    static void Take(Body b, string item, GalHack.Arms.WeaponDef weapon)
    {
        if (item == b.Item) return;
        b.Held?.Holder.Free();
        (b.Item, b.Weapon) = (item, weapon);
        b.Held = item == null ? null : HeldModel.Hang(b.View, item, weapon);
        b.Rig.Carry(b.Held?.Prop ?? "");
        Taken++;
        if (b.Held == null || !b.Own) return;
        foreach (Node n in b.Held.Holder.FindChildren("*", nameof(MeshInstance3D), owned: false)) ((MeshInstance3D)n).Layers = 1u << (BodyLayer - 1);
    }

    /// <summary>How many times a figure's hand has taken up or put down something (tests: never when nothing changed).</summary>
    public static int Taken { get; private set; }

    /// <summary>What a figure is drawn holding, or null.</summary>
    public static HeldModel HeldOf(Node3D figure) => figure != null && Bodies.TryGetValue(figure, out Body b) ? b.Held : null;

    /// <summary>The rig a figure is posed on (tests).</summary>
    public static HumanRig RigOf(Node3D figure) => Bodies.TryGetValue(figure, out Body b) ? b.Rig : null;

    /// <summary>A figure's clock put on to where its slow sway is this far round (<see cref="HumanRig.SwayAt"/>), rather than waited for (tests).</summary>
    public static void SwayTo(Node3D figure, float round)
    {
        if (Bodies.TryGetValue(figure, out Body b)) b.Clock = b.Rig.SwayAt(b.Clock, round);
    }

    /// <summary>Where a figure's piece of this name is drawn, in the figure's frame (tests).</summary>
    public static Transform3D? DrawnAt(Node3D figure, string piece) =>
        Bodies.TryGetValue(figure, out Body b) && b.Rig.Layout.Pieces.FindIndex(p => p.Name == piece) is >= 0 and int i && b.View.Drawn != null ? b.View.Drawn[i] : null;

    /// <summary>How long what is held takes up to where it is aimed, and down again, s.</summary>
    const float RaiseSeconds = 0.12f, LowerSeconds = 0.35f;

    /// <summary>Puts the helmet on the figure or takes it off (<paramref name="open"/>: off).</summary>
    public static void SetHelmet(Node3D figure, bool open)
    {
        if (Bodies.TryGetValue(figure, out Body b) && b.Helmet == open) Dress(figure, b, !open);
    }

    /// <summary>
    /// The render layers (1-based, as a camera's cull mask counts them) the figure is drawn on: a
    /// first-person camera leaves out the body on foot, where the hands stand in for it, and only
    /// the head when seated, where the eye is inside the helmet and the view down shows the lap.
    /// </summary>
    public const int BodyLayer = 2, HeadLayer = 3;

    /// <summary>The sleeper as it sits (<see cref="Slice.Player.Sitter"/>), measured with its helmet on: it fits a seat either way.</summary>
    public static Sitter Sitter => Sitter.Of(Helmeted);

    /// <summary>Every triangle the figure draws, in its frame (feet at the origin, -Z ahead).</summary>
    public static List<Vector3[]> Triangles(Node3D figure)
    {
        var all = new List<Vector3[]>();
        if (!Bodies.TryGetValue(figure, out Body b)) return all;
        for (int i = 0; i < b.Rig.Pose.Length; i++)
            if (b.View.Part(i) is { Mesh: Mesh mesh } part) all.AddRange(Sitter.Faces(mesh, b.View.Transform * part.Transform));
        return all;
    }

    /// <summary>How long a gesture plays on the body, seconds.</summary>
    public const float GestureSeconds = 1.7f;

    /// <summary>The sleeper's gestures as the people's body language: the same rig makes both.</summary>
    static BodyAct Act(PlayerGesture? g) => g switch
    {
        PlayerGesture.Wave => BodyAct.Greet,
        PlayerGesture.Beckon => BodyAct.Beckon,
        PlayerGesture.HandsUp => BodyAct.HandsUp,
        PlayerGesture.Stop => BodyAct.Warn,
        PlayerGesture.Point => BodyAct.Point,
        PlayerGesture.Threaten => BodyAct.Taunt,
        PlayerGesture.Thanks => BodyAct.Thanks,
        _ => BodyAct.None,
    };

    /// <summary>A standing figure making a gesture <paramref name="t"/> seconds after it was made.</summary>
    public static void Pose(Node3D figure, PlayerGesture? gesture, float t) => Drive(figure, new SleeperMotion { Grounded = true }, gesture, t, 0f);

    /// <summary>
    /// Poses the figure for what the walker is doing: walking and running by its speed, crouched,
    /// tucked in a jump and straighter in a fall, hanging under the jetpack, laid out swimming, hand
    /// over hand on a ladder, astride the hover bike with its hands on the bars, in a chair. A
    /// gesture <paramref name="t"/> seconds old plays on its arms while it lasts. The figure's own
    /// frame is the one it stands in (feet at the origin, -Z the way it faces): the caller places it.
    /// </summary>
    public static void Drive(Node3D figure, in SleeperMotion m, PlayerGesture? gesture, float t, float dt)
    {
        if (figure == null || !Bodies.TryGetValue(figure, out Body b)) return;
        Figure f = b.Rig.Species.Figure;
        int Piece(string name) => b.Rig.Layout.Pieces.FindIndex(p => p.Name == name);
        int foot0 = Piece("leg0f"), foot1 = Piece("leg1f");
        b.Clock += dt;
        bool air = !m.Grounded && !m.Ladder && !m.Swimming && !m.Riding && !m.Seated;
        float speed = m.Riding || m.Seated ? 0f : m.Ladder ? MathF.Abs(m.Climb) * 1.6f : m.Swimming ? MathF.Max(m.Speed, 1.1f) : air ? 0f : m.Speed;
        b.Walked += speed * dt;
        bool eased = dt > 0f;
        float k = eased ? 1f - MathF.Exp(-10f * dt) : 1f;
        // The legs come up under a jump and hang under the jetpack; they straighten as it falls.
        float tuck = !air ? 0f : m.Jetting || m.Floating ? 0.3f : m.Climb > 0.5f ? 0.55f : m.Climb < -3f ? 0.12f : 0.3f;
        b.Air = Mathf.Lerp(b.Air, tuck, k);
        b.Flown = Mathf.Lerp(b.Flown, air ? 1f : 0f, k);
        b.Crouch = Mathf.Lerp(b.Crouch, m.Crouched && m.Grounded ? 1f : m.Riding ? 0.6f : 0f, k);
        float sit = m.Riding || m.Seated ? 1f : 0f;
        b.Seat = eased ? Mathf.MoveToward(b.Seat, sit, 4f * dt) : sit;
        float w = gesture == null || t < 0f || t > GestureSeconds ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Min(t / 0.25f, (GestureSeconds - t) / 0.35f));
        BodyAct act = w > 0f ? Act(gesture) : BodyAct.None;
        // In the air the hips stay where they were and the feet come up to them.
        float lift = f.LegLength * 0.42f * b.Air;
        // In a chair the hips go onto its seat (the rig sits them at the lower leg's height over the feet); the feet below.
        if (m.Seated) lift += Sitter.Lift(f, m.SeatDrop, m.Sit.Rise) * b.Seat;
        Vector3 aim = new Vector3(0f, 1.45f, 0f) + new Vector3(0f, MathF.Sin(m.Pitch), -MathF.Cos(m.Pitch)) * 5f;
        // What is in the hand: up as the trigger is pressed, down a while after it is let go.
        Take(b, m.Holds.Item, m.Weapon);
        if (m.Holds.Up) b.Aim = m.HeldAt;
        float wantUp = m.Holds.Up ? 1f : 0f;
        b.Up = b.Held == null ? 0f : eased ? Mathf.MoveToward(b.Up, wantUp, dt / (m.Holds.Up ? RaiseSeconds : LowerSeconds)) : wantUp;
        bool rungs = m.Ladder, armed = b.Held != null, draws = armed && b.Rig.Draws; // (a bow drawn on a ladder has both hands; after it they go back to the rungs)
        b.Rig.Drive(new Gesture
        {
            Feet = Vector3.Up * lift,
            Speed = speed,
            Walked = b.Walked,
            Crouch = MathF.Max(b.Crouch, b.Air),
            Sit = b.Seat,
            Reach = rungs && !armed ? 0.85f : 0f,
            Aim = Mathf.SmoothStep(0f, 1f, b.Up),
            AimAt = b.Up > 0f ? b.Aim : null,
            Out = armed,
            Loosed = m.Holds.Empty,
            OneAway = rungs && !draws ? 1f : 0f,
            Short = 1f - figure.Scale.Y,
            Room = m.Room,
            Beside = m.Beside,
            Roof = m.Roof,
            Long = b.Held?.Long(f) ?? 0f,
            Behind = b.Held?.Behind(f) ?? 0f,
            Act = act,
            ActAmount = w,
            ActAt = aim,
            Clock = b.Clock,
            Style = 0,
        });
        // The hands and feet that hold on to something: the bike's bars and its footrests, a ladder's rungs.
        if (m.Riding && b.Seat > 0.5f)
        {
            Vector3 bar = Slice.Vehicles.BikeModel.Grip - Slice.Vehicles.BikeModel.Rider;
            Hold(b, f, bar with { X = -bar.X }, bar);
            Stand(b, f, new Vector3(-0.34f, 0.27f, -0.4f), new Vector3(0.34f, 0.27f, -0.4f));
        }
        else if (m.Seated && b.Seat > 0.5f && foot0 >= 0 && foot1 >= 0)
        {
            Sitter.Legs(b.Rig, f, m.Sit.Tilt, m.Sit.Swing);
            Sitter.Arms(b.Rig, m.SeatDrop, m.Sit); // (the helmeted body's answers, helmet on or off: its pose was worked out for that one, on a worker)
        }
        else if (m.Ladder)
        {
            float c = MathF.Tau * b.Walked / (f.LegLength * 1.36f);
            Grip(b, new Vector3(-0.2f, 1.62f + 0.16f * MathF.Sin(c), -0.38f), new Vector3(0.2f, 1.62f - 0.16f * MathF.Sin(c), -0.38f), !armed ? Both : draws ? Neither : 1 - b.Rig.CarriedBy);
        }
        else if (b.Flown > 0.01f && foot0 >= 0 && foot1 >= 0)
        {
            // Off the ground the legs stop walking: one knee up through a jump, both trailing under the
            // jetpack, loose and apart in a fall.
            (Vector3 l, Vector3 r) = m.Jetting || m.Floating ? (new Vector3(-0.13f, 0.24f, 0.2f), new Vector3(0.14f, 0.34f, 0.12f))
                : m.Climb > -3f ? (new Vector3(-0.12f, 0.42f, -0.22f), new Vector3(0.13f, 0.16f, 0.22f))
                : (new Vector3(-0.2f, 0.08f, -0.06f), new Vector3(0.2f, 0.14f, 0.1f));
            Vector3 down = Vector3.Up * f.Ankle;
            Stand(b, f, (b.Rig.Pose[foot0].Origin - down).Lerp(l, b.Flown), (b.Rig.Pose[foot1].Origin - down).Lerp(r, b.Flown));
        }
        if (armed)
        {
            b.Held.At(b.Rig.CarriedAt, f);
            b.Held.Work(m.Holds, dt);
        }
        b.View.Sync();
    }

    /// <summary>
    /// Both hands closed round a bar lying across the figure, at two places on it, in the figure's frame: palms down on it, and each
    /// wrist where its fist (<see cref="HandMake.Fist"/>, at the figure's own size) has the bar running through it.
    /// </summary>
    static void Hold(Body b, Figure f, Vector3 left, Vector3 right)
    {
        Transform3D torso = b.Rig.Pose[b.Rig.Layout.Pieces.FindIndex(p => p.Name == "body")];
        for (int i = 0; i < 2; i++)
        {
            Vector3 bar = i == 0 ? left : right, palm = Vector3.Down, elbow = (torso.Basis.Z * 0.2f + Vector3.Down * 0.8f + torso.Basis.X * (i == 0 ? -1f : 1f) * 0.5f).Normalized();
            Vector3 wrist = bar + (Vector3.Back * HandMake.Fist.Y - palm * HandMake.Fist.Z) * HandMake.Size(f, i);
            Sitter.Reach(b.Rig, i, wrist, elbow, palm, HandShape.Fist);
        }
    }

    /// <summary>Re-reaches both arms from their shoulders to two hand holds, in the figure's frame; or one alone (0 left, 1 right), the other holding something else.</summary>
    const int Both = -1, Neither = 2;

    static void Grip(Body b, Vector3 left, Vector3 right, int one)
    {
        Basis torso = b.Rig.Pose[b.Rig.Layout.Pieces.FindIndex(p => p.Name == "body")].Basis;
        for (int i = 0; i < 2; i++)
            if (one == Both || i == one) Sitter.Reach(b.Rig, i, i == 0 ? left : right, (torso.Z * 0.4f + Vector3.Down * 0.6f + torso.X * (i == 0 ? -1f : 1f) * 0.5f).Normalized());
    }

    /// <summary>Re-reaches both legs from their hips to two footholds, in the figure's frame.</summary>
    static void Stand(Body b, Figure f, Vector3 left, Vector3 right)
    {
        Transform3D[] p = b.Rig.Pose;
        var names = b.Rig.Layout.Pieces;
        for (int i = 0; i < 2; i++)
        {
            int u = names.FindIndex(q => q.Name == $"leg{i}u"), l = names.FindIndex(q => q.Name == $"leg{i}l"), ft = names.FindIndex(q => q.Name == $"leg{i}f");
            if (u < 0 || l < 0) continue;
            float side = i == 0 ? -1f : 1f;
            Vector3 hip = p[u].Origin, foot = (i == 0 ? left : right) + Vector3.Up * f.Ankle;
            (Vector3 knee, Vector3 drawn) = LeggedRig.SolveIK(hip, foot, f.UpperLeg, f.LowerLeg, (Vector3.Forward + Vector3.Right * side * 0.5f).Normalized());
            p[u] = Geo.Segment(hip, knee, Vector3.Right);
            p[l] = Geo.Segment(knee, drawn, Vector3.Right);
            if (ft >= 0) p[ft] = new Transform3D(Basis.Identity, drawn);
        }
    }

    /// <summary>The figure's right wrist, in the world (tests: is it raised?).</summary>
    public static Vector3 RightHand(Node3D figure)
    {
        if (figure == null || !Bodies.TryGetValue(figure, out Body b)) return figure?.GlobalPosition ?? default;
        int l = b.Rig.Layout.Pieces.FindIndex(p => p.Name == "arm1l");
        return l < 0 ? figure.GlobalPosition : figure.ToGlobal(b.Rig.Pose[l] * new Vector3(0f, b.Rig.Species.Figure.ForearmOf(1), 0f));
    }

    /// <summary>The figure's two feet, in its own frame (tests: do they move?).</summary>
    public static (Vector3 left, Vector3 right) Feet(Node3D figure)
    {
        if (figure == null || !Bodies.TryGetValue(figure, out Body b)) return default;
        int l = b.Rig.Layout.Pieces.FindIndex(p => p.Name == "leg0f"), r = b.Rig.Layout.Pieces.FindIndex(p => p.Name == "leg1f");
        return l >= 0 && r >= 0 ? (b.Rig.Pose[l].Origin, b.Rig.Pose[r].Origin) : default;
    }
}
