using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using DiegeticUi.Screens;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Start;

/// <summary>
/// A cryopod: one cryopod block on a structure (the start's pod made a block, F8), drawn and collided by the block, its glass lid shut
/// across its front until it slides round behind its port flank (the block open). Every cryopod block has one, made with the block and
/// gone with it (<see cref="Vessel.Pods"/>, the one registry: a start bunker's and a player's alike). A working pod is a respawn point
/// and can be home (owner, 15 Dec: "cryo booths are the only placed we can set as home for respawns"); a dead one (the block in its
/// other mode: frosted glass, a dull red lamp) is neither. A start pod is the wake point of its own sleeper (owner decision 4): in the
/// start bunker the pods are dead, their sleepers slumped inside, until a sleeper wakes in one (and their locker is theirs). What it adds to
/// the block is its sleeper's: the light, its slot's marks in a row of pods, and the slumped figure.
/// </summary>
public partial class CryoPod : Node3D
{
    /// <summary>
    /// How far out of its middle a body steps out of it, m: clear of it, and within the cell before it, its own (a body 0.35 m round ends
    /// 5 cm short of whatever stands past that cell).
    /// </summary>
    const float Out = 1.1f;

    /// <summary>Its ID, what a sleeper's respawn choices hold: its block's own (<see cref="Vessel.BlockId"/>).</summary>
    public PodId Id { get; private set; }

    /// <summary>The structure holding it, and its block's anchor there.</summary>
    public Vessel Vessel { get; private set; }
    public Int3 Cell { get; private set; }

    /// <summary>The world holding it (its structure's).</summary>
    public SurfaceZone World => Vessel.Zone;

    /// <summary>The sleeper whose start pod it is (who woke in it first), or null.</summary>
    public Sleeper Sleeper { get; private set; }

    /// <summary>Its place in a row of pods (a start bunker's: the number on its glass less one, and its locker's slot), or -1.</summary>
    public int Slot { get; private set; } = -1;

    /// <summary>Where a sleeper stands in it (feet, on its base) and just outside its front, in its structure's frame, m; its up there, and out of its front.</summary>
    N.Vector3 _stand, _front, _up, _ahead, _face;

    /// <summary>
    /// The pod of the cryopod block anchored at <paramref name="cell"/> on a structure, set under its node <paramref name="at"/> at the
    /// bottom middle of its back cells, the pod itself (the front ones are its way out, its own and empty), facing out of the block's front (only <see cref="Vessel.Pods"/> makes one).
    /// </summary>
    public static CryoPod On(Vessel v, Int3 cell, PodId id, Node3D at)
    {
        Structure s = v.Structure;
        s.TryGet(cell, out Block b);
        Mat3 turn = Orientations.Matrix(b.Rot);
        N.Vector3 up = turn.Apply(N.Vector3.UnitY), front = turn.Apply((s.LookOf(b).Front ?? Dir.NegZ).Normal());
        float before = (s.TypeOf(b).Size[(s.LookOf(b).Front ?? Dir.NegZ).Axis()] - 1) / 2f; // from its back cells' middle to its block's
        N.Vector3 foot = (s.PointOf(cell, b, new N.Vector3(0f, -0.5f, 0f)) - front * before) * s.Grid.CellSize;
        var pod = new CryoPod
        {
            Name = "Cryopod", Vessel = v, Cell = cell, Id = id,
            _stand = foot + up * Looks.CryopodFloor, _front = foot + front * Out, _up = up, _ahead = front, _face = foot + front * 0.5f,
        };
        at.AddChild(pod);
        pod.Transform = new Transform3D(Basis.LookingAt(front.ToGodot(), up.ToGodot()), foot.ToGodot());
        return pod;
    }

    /// <summary>Its block: the cryopod as it stands, open or shut (its lid), working or dead (its mode).</summary>
    public Block Block => Vessel.Structure.TryGet(Cell, out Block b) ? b : default;

    /// <summary>It works: its block stands, neither broken nor in its other mode (dead, its sleeper in it).</summary>
    public bool Alive => Vessel.Structure.TryGet(Cell, out Block b) && !b.Alt && !b.Broken;

    /// <summary>Its lid is open (its block's, the one record of it).</summary>
    public bool Open => Block.Open;

    /// <summary>Where a sleeper stands in it (feet, on its base), facing out, where they wake and wake again; and just outside it.</summary>
    public Vector3 Stand => Vessel.ToWorld(_stand);
    public Vector3 Front => Vessel.ToWorld(_front);

    /// <summary>
    /// Its up in the world: its structure's, turned by its block, whatever tilt the structure stands at (a ship landed on a slope, a
    /// wreck lying as it fell). A body stands in it along this, never along the world's up.
    /// </summary>
    public Vector3 Up => (Vessel.ToWorld(_stand + _up) - Stand).Normalized();

    /// <summary>
    /// It holds a body in it as a seat holds its sitter (<see cref="Survivor.HoldIn"/>): at rest at its stand, still, its up its own,
    /// leaning with it at any tilt its structure stands at, from stepping into it (<see cref="StandsIn"/>) till its sleeper steps out.
    /// </summary>
    public Holder Holder => new(Vessel, _up, _stand);

    /// <summary>
    /// Where a body it lets go of is set down, in its structure's frame: out of its front, just clear of the deck there, as a seat sets
    /// its sitter down a step behind it (<see cref="Survivor.SetDown"/>).
    /// </summary>
    public N.Vector3 Outside => _front + _up * 0.05f;

    /// <summary>Where a body it lets go of is set down (<see cref="Outside"/>), in the world.</summary>
    public Vector3 Step => Vessel.ToWorld(Outside);

    /// <summary>
    /// Takes a body of this shape into its stand now, if it can: with no sleeper in it or just in front of it (<see cref="Busy"/>), the
    /// loose things lying in it are set out at its front (<see cref="SetOut"/>), and then the body's own capsule, standing on its base as
    /// the pod stands (<see cref="Clear"/>), must overlap nothing (the world's physics, with no room to spare). A pod is built for a body
    /// to stand in, so a body wakes standing there, at any tilt its structure stands at; only a fixed thing in its stand or its way out
    /// (<see cref="WayOut"/>: a block, a body) makes it refuse, as a seat refuses a body it can't hold, so it never takes a body it can't
    /// let out again; and the open ground's search for room (<see cref="Placement.Spot"/>) never stands in for it.
    /// </summary>
    public bool Take(IEnumerable<Sleeper> sleepers, GalHack.Physics.StuckShape shape) => Refusal(sleepers, shape) == null;

    /// <summary>Why it can't take a body of this shape now (<see cref="Take"/>), and what is in the way; null when it takes it.</summary>
    public string Refusal(IEnumerable<Sleeper> sleepers, GalHack.Physics.StuckShape shape)
    {
        if (Busy(sleepers)) return "a sleeper is in it or just before it";
        SetOut();
        if (!Clear(Stand, shape)) return $"in its stand: {InWayAt(Stand, shape)}";
        return Blocked(shape) is Vector3 at ? $"in its way out: {InWayAt(at, shape)}" : null;
    }

    /// <summary>A refusal's head for a sleeper to read (<see cref="Refusal"/>): what is wrong, without the account of what is in the way.</summary>
    public static string Head(string refusal) => refusal.Split(':')[0] is var head && head.StartsWith("in its") ? $"something {head}" : head;

    /// <summary>What a body of this shape with its feet here overlaps (<see cref="Clear"/>), by name and place, for a refusal's account.</summary>
    string InWayAt(Vector3 feet, GalHack.Physics.StuckShape shape)
    {
        var (capsule, at) = Body(feet, shape);
        var names = World.Query.Overlaps(capsule, at, GalHack.Physics.Engine.Mask.Stand, 8).Select(h =>
            h["collider"].AsGodotObject() is Node n ? $"{n.GetParent()?.Name}/{n.Name} shape {h["shape"]}" : $"body {h["rid"].AsRid().Id} shape {h["shape"]} at {PhysicsServer3D.BodyGetState(h["rid"].AsRid(), PhysicsServer3D.BodyState.Transform).AsTransform3D().Origin}");
        var touch = World.Query.Collide(capsule, at, GalHack.Physics.Engine.Mask.Stand, 8).Select(p => Vessel.Body.FromWorld(p.ToNumerics()).ToString("F2"));
        return $"{string.Join(", ", names)}; touching at {string.Join(" ", touch)} in its structure's frame, the feet at {Vessel.Body.FromWorld(feet.ToNumerics()):F2}";
    }

    /// <summary>
    /// The body it holds can step out of it now (Game.PodHolding): its lid is open, no other sleeper is in it or just before it
    /// (<see cref="Busy"/>, as <see cref="Take"/> waits), and, the loose things in its step set out (<see cref="SetOut"/>), its way out is
    /// clear for the body (<see cref="WayOut"/>). Until then it holds the body still.
    /// </summary>
    public bool LetsOut(Sleeper s, IEnumerable<Sleeper> sleepers)
    {
        if (!Open || Busy(sleepers.Where(o => o != s))) return false;
        SetOut();
        return WayOut(s.Body.Body.Shape);
    }

    /// <summary>
    /// Nothing stands in the way out of it for a body of this shape, from its front face to its <see cref="Step"/>: the body, standing as
    /// the pod stands, overlaps nothing (<see cref="Clear"/>) just out of its face, at its step, nor anywhere between (no more than its own
    /// radius apart). A body is set down at the step, not walked there, so a thin wall against the pod must stop it here.
    /// </summary>
    bool WayOut(GalHack.Physics.StuckShape shape) => Blocked(shape) == null;

    /// <summary>The first place (feet, in the world) on the way out of it where a body of this shape overlaps something (<see cref="WayOut"/>), or null.</summary>
    Vector3? Blocked(GalHack.Physics.StuckShape shape)
    {
        float back = Out - Vessel.Structure.Grid.CellSize / 2f - shape.Radius - 0.01f; // from its step to just out of its face
        int parts = System.Math.Max(1, Mathf.CeilToInt(back / shape.Radius));
        return Enumerable.Range(0, parts + 1).Select(i => (Vector3?)Vessel.ToWorld(Outside - _ahead * (back * i / parts))).FirstOrDefault(at => !Clear(at.Value, shape));
    }

    /// <summary>
    /// Its stand and its step are for its sleeper: every bag lying in its box or where a body steps out of it (a death bag, things set
    /// down) is set out just beyond that step through the item placement path (<see cref="Slice.Items.Lootables.SetDown"/>), never left
    /// to keep its sleeper in or out.
    /// </summary>
    public void SetOut()
    {
        foreach (Slice.Items.Lootable l in World.Loot.All.Where(l => l.Kind == Slice.Items.LootKind.Bag && (Holds(l) || InStep(l))).ToList())
            World.Loot.SetDown(l, Vessel.ToWorld(_front + _ahead * 0.75f));
    }

    /// <summary>A bag lies where a body steps out of it: its middle within the widest body's reach of the step, across its up.</summary>
    bool InStep(Slice.Items.Lootable l)
    {
        Vector3 d = l.WorldPosition + l.WorldUp * (Slice.Items.Lootables.BagHeight / 2f) - Step, up = Up;
        return (d - up * d.Dot(up)).Length() < Survivor.Radius + Slice.Items.Lootables.BagRadius && System.MathF.Abs(d.Dot(up)) < 1f;
    }

    /// <summary>A bag lies in its box: its middle, or its edge at any side.</summary>
    bool Holds(Slice.Items.Lootable l)
    {
        Vector3 mid = l.WorldPosition + l.WorldUp * (Slice.Items.Lootables.BagHeight / 2f);
        const float r = Slice.Items.Lootables.BagRadius;
        return In(mid) || In(mid + new Vector3(r, 0f, 0f)) || In(mid - new Vector3(r, 0f, 0f)) || In(mid + new Vector3(0f, 0f, r)) || In(mid - new Vector3(0f, 0f, r));
    }

    /// <summary>A point lies inside the pod: in its block's cells on its structure, behind its front face (the cells before that are its way out).</summary>
    public bool In(Vector3 p)
    {
        N.Vector3 at = Vessel.Body.FromWorld(p.ToNumerics());
        return Vessel.Structure.TryGetBlock(StructureBridge.CellAt(Vessel.Structure, at), out Int3 anchor, out _) && anchor == Cell && N.Vector3.Dot(at - _face, _ahead) <= 0f;
    }

    /// <summary>
    /// A body of this shape with its feet here, standing as the pod stands (along its <see cref="Up"/>), overlaps nothing it collides
    /// with (its capsule a centimetre off what it stands on).
    /// </summary>
    public bool Clear(Vector3 feet, GalHack.Physics.StuckShape shape)
    {
        var (capsule, at) = Body(feet, shape);
        return !World.Query.Touches(capsule, at, GalHack.Physics.Engine.Mask.Stand);
    }

    /// <summary>A body of this shape as a capsule, its feet here, standing as the pod stands.</summary>
    (CapsuleShape3D Capsule, Transform3D At) Body(Vector3 feet, GalHack.Physics.StuckShape shape)
    {
        Vector3 up = Up;
        return (new CapsuleShape3D { Radius = shape.Radius, Height = shape.Height },
            new Transform3D(new Basis(new Quaternion(Vector3.Up, up)), feet + up * (shape.Height / 2f + 0.01f)));
    }

    /// <summary>A body with its feet here stands in it: half a metre up its <see cref="Up"/> from them lies in its box.</summary>
    public bool StandsIn(Vector3 feet) => In(feet + Up * 0.5f);

    /// <summary>A sleeper is in it or just in front of it (a pod takes one waking sleeper at a time).</summary>
    public bool Busy(IEnumerable<Sleeper> sleepers) =>
        sleepers.Any(s => !s.Suit.Dead && s.Body.Zone == World && (s.Body.WorldFeet.DistanceTo(Stand) < 0.6f || s.Body.WorldFeet.DistanceTo(Front) < 0.6f));

    /// <summary>Its slot's marks (<see cref="CountedMarks"/>), drawn on the pane of the screen in its roof's front band; lit while it works, dark dead. Null with no slot.</summary>
    public Node3D Marks { get; private set; }
    readonly LampMaterial _ink = new(new Color("cfefff"), roughness: 0.6f);
    readonly List<Node> _look = new();

    /// <summary>
    /// Its place in a row of pods (a start bunker's, as it is furnished): its slot's marks, flat on the pane of its marks'
    /// screen to starboard of the status lamp's (owner, 12 Dec: "Screens are set into a face"), <see cref="DeviceDetail.OnPane"/> on it so they never fight it
    /// (pod local: the sheet turned round, +z to the back, y up from the block's bottom; its starboard is +x).
    /// </summary>
    public void InRow(int slot)
    {
        Slot = slot;
        Marks = CountedMarks.Build(slot + 1, 0.045f, DeviceDetail.OnPane, _ink);
        Marks.Position = new Vector3(0.5f - Looks.CryopodMarks, Looks.CryopodBand, DeviceDetail.PaneDepth - Looks.CryopodFace);
        AddChild(Marks);
    }

    /// <summary>Its sleeper died in it, long ago: it is dead (its block in its other mode), the sleeper slumped inside, until one wakes in it.</summary>
    public void Die() => Mode(dead: true);

    /// <summary>
    /// A sleeper wakes in it for the first time: it is their start pod and comes alive for them.
    /// </summary>
    public void Wake(Sleeper sleeper)
    {
        Sleeper = sleeper;
        Mode(dead: false);
    }

    /// <summary>Its block's mode, working or dead (looks only: both glasses are the one lid), and its look with it.</summary>
    void Mode(bool dead)
    {
        Vessel.FlagBlock(Cell, BlockFlags.Alt, dead, t => t.IsCryopod);
        if (IsNodeReady()) Look();
    }

    public override void _Ready()
    {
        _lid = Open ? 1f : 0f;
        _lidTo = System.MathF.Max(_lidTo, _lid); // (opened before it came in: it opens now)
        Look();
    }

    bool _alive;

    /// <summary>Its structure was edited: its look follows when it broke or was mended.</summary>
    public void Edited()
    {
        if (IsNodeReady() && _alive != Alive) Look();
    }

    /// <summary>
    /// How it looks, working or dead (its block's mode: the glass clear or frosted, the status lamp blue or red): its marks lit and its
    /// cold light, or its marks dark (dead or broken) and a slumped sleeper in a dead one.
    /// </summary>
    void Look()
    {
        foreach (Node n in _look) n.QueueFree();
        _look.Clear();
        bool alive = _alive = Alive;
        _ink.Show(alive ? new Color("cfefff") : new Color("4a5262"), alive ? 1.5f : 0f); // dead: dull, unlit, still read on the band
        if (alive) _look.Add(new OmniLight3D { Name = "Glow", Position = new Vector3(0f, 1.885f, -0.1f), LightColor = new Color(0.45f, 0.8f, 1f), LightEnergy = 1.4f, OmniRange = 3.5f });
        else if (Block.Alt)
        {
            // Its sleeper, slumped against the back (the sleeper's own figure, in grey), on the pod's base.
            Node3D sleeper = Slice.Player.CharacterModel.Build();
            sleeper.Name = "Sleeper";
            sleeper.Position = new Vector3(0f, Looks.CryopodFloor, 0.1f);
            sleeper.Rotation = new Vector3(0.12f, Mathf.Pi, 0.08f);
            sleeper.Scale = Vector3.One * 0.95f;
            Grey(sleeper);
            _look.Add(sleeper);
        }
        foreach (Node n in _look) AddChild(n);
    }

    /// <summary>Opens the lid: it swings out and slides round behind the port flank; once it lies there the way out is clear (<see cref="Open"/>).</summary>
    public void OpenLid() => _lidTo = 1f;

    /// <summary>Where its lid stands and is going, and whether it shuts once nobody is in its way (for a test's account).</summary>
    public string LidState => $"lid {_lid:F2} going {_lidTo:F0}{(_used ? ", to shut" : "")}, {(Open ? "open" : "shut")}";

    /// <summary>How far open its lid stands (0 shut, 1 slid round), and where it is going.</summary>
    float _lid, _lidTo;
    bool _ajar;

    /// <summary>Seconds its lid takes to swing out and slide round, or back; and how long it stands open with nobody to use it before it shuts.</summary>
    const float LidSeconds = 1.4f, ShutAfter = 1f;

    /// <summary>Seconds it has stood open with nobody stepping in or out of it.</summary>
    float _unused;

    /// <summary>A sleeper has stepped in or out since its lid last shut: it shuts once nobody else is in its way.</summary>
    bool _used;

    /// <summary>A sleeper stepped into it or out of it (Game.PodHolding): its lid shuts behind them, or shortly after they have gone.</summary>
    public void Used()
    {
        _used = true;
        _unused = 0f;
    }

    /// <summary>
    /// Its lid, each tick (owner, 18 Dec: "the cryo booth doors with swing outward and then slide into a recess along the chamber"; "The door
    /// should close behind when entering, and close against after shortly departing"): it moves toward where it is going, drawn by the
    /// block's own lid (<see cref="Structure.SetAjar"/>). Standing open with nobody but the body it holds in its way for a moment, it shuts:
    /// behind a sleeper who steps in, and after one who has stepped out (<see cref="Used"/>); opened for any other reason, it stands open; and it
    /// never shuts on anyone. The block's Open flag stays the
    /// truth for collision and the way out: set as the lid comes to lie open, cleared as it starts to shut.
    /// </summary>
    public override void _PhysicsProcess(double delta)
    {
        if (!IsInstanceValid(Vessel?.Node) || !Vessel.Structure.TryGet(Cell, out Block b)) return;
        float dt = (float)delta;
        Steam();
        if (_lid == _lidTo && b.Open != _lid > 0.5f) _lid = _lidTo = b.Open ? 1f : 0f; // (set open or shut by something else: a blueprint, the build tool)
        bool inWay = InWay();
        if (_used && _lidTo > 0.5f && _lid >= 1f)
        {
            _unused = inWay ? 0f : _unused + dt;
            if (_unused >= ShutAfter) (_lidTo, _used) = (0f, false);
        }
        else _unused = 0f;
        if (_lidTo < 0.5f && _lid > 0f && inWay) _lidTo = 1f;
        if (_lid == _lidTo)
        {
            if (_ajar) Vessel.Structure.SetAjar(Cell, null);
            _ajar = false;
            return;
        }
        float was = _lid;
        _lid = Mathf.MoveToward(_lid, _lidTo, dt / LidSeconds);
        Vessel.Structure.SetAjar(Cell, (was, _lid));
        _ajar = true;
        if (_lid >= 1f && !b.Open) Vessel.FlagBlock(Cell, BlockFlags.Open, true, _ => false);
        else if (_lidTo < 0.5f && b.Open) Vessel.FlagBlock(Cell, BlockFlags.Open, false, _ => false);
    }

    /// <summary>A sleeper stands where its lid swings or in it, other than the body it holds.</summary>
    bool InWay()
    {
        Holder held = Holder;
        Vector3 face = Vessel.ToWorld(_face);
        return World.Sleepers.Any(s => !s.Suit.Dead && s.Body.Zone == World && s.Body.HeldIn != held
            && (StandsIn(s.Body.WorldFeet) || s.Body.WorldFeet.DistanceTo(face) < 1.3f)); // (its lid swings 0.88 m out of its front, and a body is 0.35 m round)
    }

    /// <summary>A dead sleeper: every part grey and on the main render layer (the sleeper's own figure is hidden in first person).</summary>
    static void Grey(Node n)
    {
        if (n is GeometryInstance3D g)
        {
            g.Layers = 1;
            g.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.34f, 0.38f), Roughness = 0.9f };
        }
        foreach (Node c in n.GetChildren()) Grey(c);
    }
}
