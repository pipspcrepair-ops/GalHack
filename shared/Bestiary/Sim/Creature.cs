using System.Collections.Generic;
using Godot;

namespace Wildlife;

public enum CState { Idle, Wander, Graze, Flee, Stalk, Chase, Hidden, Lurk, Warn, ReturnHome, Scavenge, Eat, Follow, Freeze, Root, Rest, Patrol, Tell, Guard, InWalls }

/// <summary>Every attack runs wind-up, lunge, recover. The wind-up is the telegraph.</summary>
public enum AttackPhase { None, Windup, Lunge, Recover, Hold }

/// <summary>What a strike is made with (<see cref="Strikes"/>): the jaws or head, a charge on the horns, a foot brought down, the tail swept round.</summary>
public enum AttackMove { Bite, Charge, Stomp, Swipe }

/// <summary>How a body ends: it falls (and ragdolls), it is blown apart into pieces of itself, or it is burned away to ash.</summary>
public enum BodyEnd { Fall, Gib, Vaporise }

public enum HopPhase { Ground, Crouch, Air, Land }

/// <summary>Something creatures can see, flee from and attack: a player on foot or in a vessel.</summary>
public interface ITarget
{
    string Name { get; }
    /// <summary>Feet position.</summary>
    Vector3 Position { get; }
    /// <summary>Where it is looking (living boulders only move while you look away).</summary>
    Vector3 Forward { get; }
    Health Health { get; }
    /// <summary>On foot and alive. A player in the hovercraft scares creatures but can't be bitten.</summary>
    bool Attackable { get; }
    /// <summary>Multiplies flee distances: a roaring hovercraft is scarier than someone walking.</summary>
    float ThreatScale { get; }
    /// <summary>The light they carry, 0 none to 1: a torch gives you away however dark it is.</summary>
    float Lamp => 0f;
    /// <summary>Low to the ground (a player holding crouch): quieter to the ear, and a smaller target to the eye.</summary>
    bool Crouched => false;
    /// <summary>How far down into a crouch their body is now, 0 standing to 1: <see cref="LowBody"/>'s heights are read by it.</summary>
    float Low => Crouched ? 1f : 0f;
    /// <summary>A weapon in their hands: aimed (<see cref="Forward"/> on someone) it is a threat people read.</summary>
    bool Drawn => false;
}

/// <summary>One height on a sleeper's body, m over the feet, standing and crouched: between the two it glides, by how far down they are.</summary>
public readonly record struct Stature(float Standing, float Crouched)
{
    public float At(float low) => low <= 0f ? Standing : low >= 1f ? Crouched : Mathf.Lerp(Standing, Crouched, low);
}

/// <summary>
/// How a sleeper's body stands as they get down and up again, all in one place: what walls stop, the eye, and what shots, blows, grips and
/// creatures' eyes meet. All of it goes by the one <see cref="ITarget.Low"/>, so that no part of them is down before another. A lower state, or
/// one with a shape of its own instead of a height, belongs here too.
/// </summary>
public static class LowBody
{
    public const float Standing = 1.8f, Crouched = 1.1f, StandingEye = 1.6f, CrouchedEye = 0.95f;

    /// <summary>What walls stop, and where the eye is.</summary>
    public static readonly Stature Body = new(Standing, Crouched), Eye = new(StandingEye, CrouchedEye);

    /// <summary>Where the line up the body ends that a shot meets it by (as thick as the game makes it), and up to where a blow does.</summary>
    public static readonly Stature Shot = Eye, Blow = new(Attacks.BodyHeight, 1.2f);

    /// <summary>The head that is seized; where they are sighted (low cover hides a crouched one); how high on them a strike lands at the most.</summary>
    public static readonly Stature Seized = new(Seizing.StandingHead, 1.05f), Sighted = new(1.4f, 0.95f), Struck = new(1.3f, 0.9f);

    /// <summary>The point that is this high on them standing: crouched, the same share of the way up their body, so always within it.</summary>
    public static float On(float standing, float low) => new Stature(standing, standing * (Crouched / Standing)).At(low);
}

/// <summary>A target the tests (and the screenshot staging) can place by hand.</summary>
public sealed class DummyTarget : ITarget
{
    public string Name { get; set; } = "Dummy";
    public Vector3 Position { get; set; }
    public Vector3 Forward { get; set; } = Vector3.Forward;
    public Health Health { get; set; } = new(100f);
    public bool Attackable { get; set; } = true;
    public float ThreatScale { get; set; } = 1f;
    public bool Crouched { get; set; }
    public bool Drawn { get; set; }
}

/// <summary>
/// One living (or dead) animal. Plain data plus a rig: the brain writes intentions into it
/// (where to go, whether to crouch, rear up or lunge), locomotion moves it over the terrain,
/// and the rig turns all of that into a pose. No nodes, so 200 of them simulate headless.
/// </summary>
public sealed class Creature
{
    public int Id;
    /// <summary>
    /// Its ID (ARCHITECTURE.md 4): a generated one's from its spawn key, one born in play its world's next made one
    /// (<see cref="WildSim.Made"/>). It carries no location, and is kept when it is carried to another sim, where its sim's
    /// <see cref="Id"/> is new. What it is remembered by, what its persistent rolls (its drops, its own stream) are seeded by, and
    /// what a shot it fires names it by.
    /// </summary>
    public ulong Born;
    /// <summary>Whose body this is when it is someone else's (a sleeper's corpse: the sleeper), its label like a bag's; null for a creature's own. It claims nothing.</summary>
    public object BodyOf;
    public Species Species;
    public Rig Rig;
    public Herd Herd;
    public Pack Pack;
    public int HerdSlot;
    /// <summary>Its place among the bodies kept apart this step (<see cref="WildSim.Spaced"/>), -1 for none.</summary>
    public int Spaced = -1;
    /// <summary>Which way there is room from others inside the distance it keeps (<see cref="Brain.Keep"/>), as last kept apart.</summary>
    public Vector3 Room;
    public Rng Rng;

    // Motion. Position is the ground point under the body (or the body itself for fliers).
    public Vector3 Position, Velocity, Home;

    /// <summary>Thrown by something bigger than itself (a tornado): in the air until it lands (<see cref="WildSim.Throw"/>).</summary>
    public bool Thrown;

    /// <summary>How a throw has turned the whole body about its middle: it tumbles in the air, and lies as it landed.</summary>
    public Quaternion Tumble = Quaternion.Identity;

    /// <summary>How fast it is tumbling, rad/s (world axes).</summary>
    public Vector3 TumbleSpin;

    /// <summary>Seconds left lying where a hard landing put it, on its side or back, before it gets up.</summary>
    public float Downed;
    public float Yaw;
    public float Age;

    // A Husk's: who it has seized and for how long, whether this lunge is a seize or a blow, when
    // it may next bring its maggots up, who it is after; and how stirred its worms are (0..1).
    public ITarget Holding;
    public float HeldFor, VomitAt, MurmurAt, Stir;
    /// <summary>When it last cried out at being struck (the game's clock, s).</summary>
    public float CriedAt = -9f;
    public bool Seizing;
    public ITarget Quarry;
    /// <summary>The Husk holding this one face to face, if any: it can do nothing else.</summary>
    public Creature HeldBy;

    // Health and death.
    public float Health;
    public bool Dead, Removed, Harvested;
    public float DeadTime, MeatLeft;
    public float HurtFlash;
    /// <summary>The last hit, for the body to show: how many so far, where it landed and the way it went (sim space), how heavy (0..1).</summary>
    public int HitSerial;
    public Vector3 HitPoint, HitDir;
    public float HitHeavy;
    /// <summary>Its weapon has shot what was in it and has nothing in it yet: a bow with no arrow on it, its string let go.</summary>
    public bool Loosed;
    /// <summary>How the body ends if this hit kills it: falls, blown apart, or burned away.</summary>
    public BodyEnd End;

    /// <summary>Where a hit landed and the way it went, precisely (the damage already told the sim it happened): the body snaps away from it.</summary>
    public void Struck(Vector3 point, Vector3 dir, float heavy = -1f)
    {
        HitPoint = point;
        if (dir.LengthSquared() > 1e-6f) HitDir = dir.Normalized();
        if (heavy >= 0f) HitHeavy = heavy;
    }
    public ITarget ProvokedBy;
    public float ProvokedAt = -999f;
    /// <summary>A chase (<see cref="Brain"/>'s Chase): whom it is after and how long it has had no whole way to them; whom it last gave up on, when, and when it next looks whether they are back within reach.</summary>
    public ITarget Chased, GaveUpOn;
    public float Unreached, GaveUpAt = -999f, ReachCheck, ChaseNearest = float.MaxValue;
    /// <summary>Giving way to another body met face to face in a narrow way (<see cref="Brain"/>'s Unstick): whom, and until when.</summary>
    public Creature GiveWayTo;
    public float GiveWayUntil;

    /// <summary>Seconds left held in the flinch of a stun, and until another stun can take it.</summary>
    public float StunFor, StunReady;

    /// <summary>
    /// A stun (the Sleeper tool's arc on a person): held where it stands, caught in the flinch of the
    /// hit just taken, doing nothing, for a moment. Not again until a while after. False if it didn't take.
    /// </summary>
    public bool Stun(float seconds, float again)
    {
        if (Dead || StunReady > 0f) return false;
        StunFor = seconds;
        StunReady = seconds + again;
        if (Rig is HumanRig human) human.HoldFlinch = seconds;
        return true;
    }


    // Brain.
    public CState State = CState.Wander;
    public float StateTime, Think;
    /// <summary>The brain runs on its own timer: time since it last thought, how long until it next does, and how long its last think covered.</summary>
    public float ThinkClock, ThinkEvery, ThinkDt = 1f / 60f;
    /// <summary>When a hunter next looks round for something to eat.</summary>
    public float PreyLookAt;
    public Vector3 Goal;
    public bool HasGoal;
    public ITarget Target;
    /// <summary>The horizontal velocity the brain asks for.</summary>
    public Vector3 Desired;
    public Vector3? FacePoint;
    /// <summary>Idling: for how long, and how far round it is looking (0 if it is feeding). Wandering: how far its heading has drifted.</summary>
    public float IdleFor, IdleLook, WanderTurn;

    // Attacks. The first attack on each target is telegraphed with the species' long wind-up.
    public AttackPhase Phase;
    public float PhaseTime, PhaseLength, WindupLength;
    public bool FirstAttack, Committed;
    public ITarget AttackTarget;
    public Vector3 AimPoint, LungeFrom, LungeTo;
    /// <summary>A lunge or charge that met a wall, a trunk or a rock on the way, and stopped there.</summary>
    public bool LungeBlocked;
    /// <summary>From its middle to the tip of its jaws, standing (see <see cref="Attacks.Jaws"/>); 0 until measured.</summary>
    public float JawsAtRest;
    /// <summary>Where its jaws end up when the lunge lands.</summary>
    public Vector3 StrikePoint;
    /// <summary>
    /// This strike: what it's made with, which leg stomps (or which side a tail sweeps to, -1 or 1),
    /// whether it has landed, and where on the victim the striking part goes for (the rig drives it there).
    /// </summary>
    public AttackMove Move;
    public int StrikeLimb;
    public bool StrikeLanded;
    public Vector3 StrikeAt;
    /// <summary>The striking part's centre last step, so a fast sweep can't pass through someone between steps.</summary>
    public Vector3 StrikerWas;
    /// <summary>Its rig's footfalls already counted (a charge pounds the ground with each), and the way it faced as a swipe began.</summary>
    public int StrikeSteps;
    public float StrikeYaw;
    public bool StrikerWasOn;
    /// <summary>How wide its mouth goes: 0 as built, 1 gaping for the bite, -1 snapped shut. Set by the strike, smoothed by the rig.</summary>
    public float Gape;
    /// <summary>A tail swept to a side, -1..1 and past (the rig bends the tail round by it).</summary>
    public float Swipe;
    readonly Dictionary<ITarget, float> _lastAttack = new();

    // Pose intentions, 0..1, smoothed by the rig. Brace is a charge's wind-up: head down,
    // pawing the ground.
    public float WantCrouch, WantHidden, WantGraze, Rear, Lunge, Alert, Brace;
    public Vector3? LookAt;
    /// <summary>
    /// A person's body language: the act it shows (a wave, a warning, hands up) and until when; how far
    /// its weapon is up (0..1: at the ready, aimed); stepping back with its eyes on something rather
    /// than turning to go.
    /// </summary>
    public BodyAct Act;
    public float ActUntil, WantAim;
    public bool Backing;
    /// <summary>A person in a fight: when it next looks for cover (its <see cref="Goal"/> while it has some).</summary>
    public float CoverIn;
    /// <summary>When a run to cover is given up if it hasn't got there (a spot it can't reach): then it fights from where it is.</summary>
    public float CoverUntil;
    /// <summary>When it last fired (the sim's clock): one that hasn't lately shoots before it goes for cover.</summary>
    public float ShotAt = -99f;
    /// <summary>The band's last event this one has taken in (someone seen, a fright), and the last gesture of yours it answered.</summary>
    public int PartySeen, Answered;

    /// <summary>Scared off by something it can't fight (a flame): until this sim time it runs from <see cref="ScaredFrom"/>, whatever its temper.</summary>
    public float ScaredUntil = -999f;
    public Vector3 ScaredFrom;

    // Fliers and floaters: target height above ground. 0 means land.
    public float Altitude;
    public bool Landed;

    // Winged bodies in the air (see Flight). A bank's turn, in radians a second, and the roll that
    // goes with it; whether the wings are working (the rig follows this); on the take-off run.
    public float TurnRate, Bank;
    public bool Flapping, Climbing, TakingOff;
    public float FlapFor, LandedAt = -999f;
    /// <summary>A dive's aim, and when the next pass may start.</summary>
    public Vector3 AirAim;
    public bool AirAimOn;
    public float NextPass = -999f;
    /// <summary>Something ahead: when next to look, how long to keep clear of it, which way, and whether up.</summary>
    public float ProbeIn, AvoidFor, AvoidSide;
    public Vector3 AvoidFrom;
    public bool AvoidClimb;

    // Hoppers.
    public HopPhase Hop;
    public float HopTime, HopCooldown;

    // Swarms: how many members are still flying, from health.
    public int SwarmAlive;

    // Zero-g (space fauna): a full orientation, since there is no ground to stand level on, and
    // for clingers the hull face they hold on to and the spot they go back to after a strike.
    public Basis Facing = Basis.Identity;
    public Hull ClingHull, HomeHull;
    public int ClingFace, HomeFace;
    public Vector3 Anchor;
    public bool Clinging => ClingHull != null;
    public List<SpaceDrops.Loot> Loot;

    // Its way (Brain.Go), on whichever grid it moves on (the ground's, or its cave's or place's cells): only when the straight line is blocked.
    public readonly List<Vector3> Path = new();
    public int PathIndex;
    public Vector3 PathGoal;
    public float PathAge;
    /// <summary>How near a waypoint on the ground counts as passed: less on a fine way among walls, whose corners are doorways.</summary>
    public float PathReach = 1.6f;
    /// <summary>Whether its last way found reached its goal (else it ends at the nearest it could get).</summary>
    public bool PathWhole = true;
    /// <summary>Its way is to be found again at its next think (it made no headway on this one).</summary>
    public bool Repath;
    /// <summary>Until when it keeps to a found way, never the straight line (it made no headway on the straight line).</summary>
    public float PathOnly = -999f;
    /// <summary>Making headway (Brain.Headway): where it last got a quarter metre on from, for how long it hasn't since while wanting to go, and whether that has had it look for another way yet.</summary>
    public Vector3 ProgressAt;
    public float StuckFor;
    public bool Repathed;
    /// <summary>Where it last stood in the open with its way going well, and a metre or more before that (what a body still stuck is put back on), with the surface's up at each.</summary>
    public Vector3 GoodAt, Behind;
    public Vector3 GoodUp = Vector3.Up, BehindUp = Vector3.Up;
    /// <summary>A flight's spot (Brain.Away): where it runs to, what from, when it was picked, and whether it has one.</summary>
    public Vector3 AwayGoal, AwayFrom;
    public float AwayAt = -999f;
    public bool HasAway;
    /// <summary>
    /// A search through its cave or place handed to a worker (<see cref="WildSim.SearchLater"/>): for its way (<see cref="Asked"/>,
    /// a way to a goal or a flight's), and whether it can reach someone it gave up on (<see cref="ReachAsked"/>); each taken on its
    /// fixed tick, the cave or place it was asked in and the goal it was for held with it.
    /// </summary>
    public IPathJob Asked, ReachAsked;
    public byte AskedFor;
    public Vector3 AskedGoal;
    public ISolidSpace AskedIn;

    /// <summary>Rig update interval in frames, set by the view by distance (1 near, more far away).</summary>
    public int RigInterval = 1;
    /// <summary>Stepped once in so many frames, with the time it missed (the view sets it: out of sight and off a way, it needs no more); mid-attack, every frame.</summary>
    public int StepEvery = 1;
    public float StepPending;
    /// <summary>How many times less often it thinks while calm, by how far off it is (the view sets it): far off, the same creature, only slower to decide.</summary>
    public float ThinkScale = 1f;
    /// <summary>Asleep where it is: too far from anyone to matter, so it isn't stepped at all (a large place's far rooms).</summary>
    public bool Dormant;
    /// <summary>Its body is drawn (whatever draws it says so; with nothing drawing, always): nothing attacks from a body that isn't.</summary>
    public bool Shown = true;
    /// <summary>Past the near ring it sees and steers by the ground and its sim's own grid: no line is cast through the world's collision for it.</summary>
    public bool NoRays;
    public float RigPending;

    // Day and night: where it rests outside its hours, and when it was last woken.
    public RestSite Rest;
    public float AwakeUntil = -999f;

    // Caves and places. A creature with a Space moves on that space's surfaces (floors, and
    // walls and ceilings if its species climbs) instead of the terrain's heights; Position is
    // the point on the surface under its body and Facing.Y the surface normal.
    public ISolidSpace Space;
    /// <summary>How far its body is held off the surface it holds.</summary>
    public float Clearance = 0.25f;
    public float CrawlSpeed;
    /// <summary>Let go (or knocked off): falling until it lands on something.</summary>
    public bool Falling;
    /// <summary>Coming down from a drop: it goes all the way to the floor, and catches no wall on the way.</summary>
    public bool Dropping;
    /// <summary>Falling because what it stood on went (not a leap or a drop of its own): the landing hurts and frightens it.</summary>
    public bool Unfloored;
    /// <summary>In water over its depth: the bank it makes for (sim frame; null: none found yet), when it last looked for one, and how far (each look further than the last).</summary>
    public Vector3? Shoreward;
    public float ShorewardAt = -999f, ShorewardReach;
    /// <summary>When it last came down from such a fall (sim time).</summary>
    public float FellAt = -999f;
    /// <summary>Last place it stood firmly, for the stuck-safety.</summary>
    public Vector3 LastFirm;
    public Vector3 LastFirmNormal = Vector3.Up;

    /// <summary>Hidden in the walls: in at <see cref="InCrack"/>, out at <see cref="CrackExit"/> after <see cref="WallLength"/> seconds.</summary>
    public Crack InCrack, CrackExit;
    public float WallTime, WallLength, ScratchTimer;
    public bool InWalls => InCrack != null;

    public AmbushPoint Ambush;
    public Nest Nest;
    /// <summary>A prowler's beat: the points it walks, back and forth.</summary>
    public List<Vector3> Route;
    public int RouteIndex, RouteStep = 1;
    /// <summary>What it is hunting among the place's creatures, and how hungry it is (0..1).</summary>
    public Creature Prey;
    public float Hunger;
    /// <summary>An ambush or a hunt giving itself away: which tell, and since when.</summary>
    public TellKind TellKind;
    public float TellStart = -999f;
    public ITarget TellTarget;
    /// <summary>The player it has noticed, and when.</summary>
    public ITarget Noticed;
    public float NoticedAt = -999f;
    /// <summary>0..1: how far it has got to noticing a player (see <see cref="Senses"/>); at 1 it has.</summary>
    public float Awareness;
    /// <summary>When a hunter by voice next clicks.</summary>
    public float NextClick;
    /// <summary>Footfalls the view has already played.</summary>
    public int StepsHeard;
    /// <summary>Inside a place: when it next makes a small sound, if it's doing anything.</summary>
    public float QuietIn;
    /// <summary>A breaker's wind-up on the block in its way, s.</summary>
    public float BreakWind;
    /// <summary>Its nerve, 0 to 1, set when it's born: how quick it is to react.</summary>
    public float Nerve = 0.5f;
    /// <summary>The herd alarm it has taken in, and when it acts on it; when it first did (tests).</summary>
    public int AlarmSeen;
    public float ReactAt, ReactedAt = -1f;
    /// <summary>The young at play: how long this dash lasts, when the next, which way.</summary>
    public float FriskFor, FriskIn;
    public Vector3 FriskDir;
    public Creature FriskAfter;
    /// <summary>Going through a dead one's things (<see cref="Brain.TargetDied"/>): where the body and its bag lie, and seconds of it left once there (0: not at it).</summary>
    public Vector3 Rummage;
    public float RummageFor;
    /// <summary>Goods tossed down to make you leave (the offer): where they were to land, seconds of it left, and when it last offered.</summary>
    public Vector3 OfferAt;
    public float OfferFor, OfferedAt = -1e9f;
    /// <summary>A Husk at the body of someone it killed, putting its worms into the face (<see cref="Brain.Infest"/>): the body, how long its face has been at theirs, when the next mouthful comes up.</summary>
    public Creature Infests;
    public float InfestFor, NextMouthful;
    /// <summary>Whether it could see or hear a player at its last think.</summary>
    public bool Sensing;
    /// <summary>Where it last knew a player, or a loud noise, to be.</summary>
    public Vector3 LastSeen;
    public float HeardAt = -999f;
    /// <summary>The last loud sound it has listened for (<see cref="WildSim.NoiseSeq"/>): each is weighed once.</summary>
    public int Listened;
    /// <summary>0..1: eyes opening, a lurker waking (the view brightens its eyes).</summary>
    public float Wake;
    // Domestic animals: the pen or town area they keep to, and (pets) who they follow.
    public Vector3 PenCenter;
    public float PenRadius;
    public ITarget Owner;
    /// <summary>The people who keep it, a wild beast on their side (<see cref="WildSim.Keep"/>): it never sets on them and fights with them.</summary>
    public IKeeper Keeper;
    /// <summary>A wild creature inside a settlement (the town has been told).</summary>
    public bool InTown;
    CreatureTarget _asTarget;
    /// <summary>This creature as prey for another.</summary>
    public CreatureTarget AsTarget => _asTarget ??= new CreatureTarget(this);

    public Stats Stats => Species.Stats;
    public float Radius => Species.Stats.Radius;
    public bool Alive => !Dead;
    public Vector3 Forward => new(-Mathf.Sin(Yaw), 0f, -Mathf.Cos(Yaw));
    public bool Attacking => Phase != AttackPhase.None;

    /// <summary>Whether its next attack on this target must be the telegraphed first one.</summary>
    public bool MustTelegraph(ITarget target, float now, CombatRules rules) =>
        !_lastAttack.TryGetValue(target, out float last) || now - last > rules.TelegraphMemorySeconds;

    public void RememberAttack(ITarget target, float now) => _lastAttack[target] = now;

    /// <summary>State changes, and those straight back to the one before within half a second: flicker (tests: there should be few).</summary>
    public int StateChanges, StateFlips;
    CState _before = CState.Wander;
    /// <summary>The last quick flip, for a test to say which.</summary>
    public string LastFlip = "";
    /// <summary>How long a calm state holds at least, s.</summary>
    public const float CalmHold = 0.6f;

    public void SetState(CState state)
    {
        if (State == state) return;
        // Calm states hold a moment before giving way to another calm state: no flicker at the edges.
        if (StateTime < CalmHold && State is CState.Idle or CState.Wander or CState.Graze && state is CState.Idle or CState.Wander or CState.Graze) return;
        StateChanges++;
        if (state == _before && StateTime < 0.5f) { StateFlips++; LastFlip = $"{_before}>{State}>{state}"; }
        _before = State;
        State = state;
        StateTime = 0f;
        HasGoal = false;
    }

    public override string ToString() => $"#{Id} {Species.Name} {State}{(Dead ? " dead" : "")}";
}

/// <summary>
/// People who keep aggressive beasts on their side (a band out in the world, a place's people): their beasts never
/// set on them, go for whom they fight, and keep at heel by one of them otherwise (<see cref="Brain"/>'s Kept).
/// </summary>
public interface IKeeper
{
    /// <summary>Whether someone is theirs (one of them, or another of their beasts), as a sim sees them.</summary>
    bool Kin(ITarget t);
    /// <summary>Whom they are fighting now, as this sim sees them; null if nobody.</summary>
    ITarget Foe(WildSim w);
    /// <summary>The one of them a beast keeps by, as this sim sees them; null once none is left (it is wild again).</summary>
    ITarget Master(WildSim w, Creature beast);
    /// <summary>Someone hurt one of their beasts (owner: "if you attack the pet that would draw the anger of their masters in the group"): as good as a hit on one of them.</summary>
    void Wronged(WildSim w, Creature beast, ITarget by);
}

/// <summary>A herd (or flock, or pack) moving as one: a shared goal, a shared alarm, a shared hunt; a band of people keeps its beasts.</summary>
public sealed class Herd : IKeeper
{
    public readonly List<Creature> Members = new();
    public Vector3 Home, Goal, Center, Velocity;
    public float GoalTimer;
    public bool Alarmed;
    public float AlarmedAt;
    public Vector3 ThreatPos;
    public ITarget Hunting;
    public int UpdatedFrame = -1; // space shoals
    public float UpdatedAt = -999f;
    public float Spread;
    /// <summary>Alarmed: when its goal (a spot away from the threat, Brain.UpdateHerd) was last picked, and where the threat was then.</summary>
    public float GoalAt = -999f;
    public Vector3 GoalFrom;
    /// <summary>People: the band they are, round a leader, and how they take to an outsider (null for animals).</summary>
    public Party Party;

    public int AliveCount
    {
        get
        {
            int n = 0;
            foreach (var m in Members) if (m.Alive) n++;
            return n;
        }
    }

    /// <summary>How many times it has taken fright: each member reacts to each fright once, in its own time.</summary>
    public int Alarms;

    public bool Kin(ITarget t) => t is CreatureTarget { Creature: var o } && (o.Herd == this || o.Keeper == this);
    public ITarget Foe(WildSim w) => Party is { Mood: PartyMood.Fighting, Foe: { } foe } ? foe : null;
    public ITarget Master(WildSim w, Creature beast) => Brain.Leader(this)?.AsTarget;

    /// <summary>Their beast hurt: each of them takes it as harm done to them (the band turns on whoever did it: <see cref="Brain"/>'s UpdateBand).</summary>
    public void Wronged(WildSim w, Creature beast, ITarget by)
    {
        foreach (Creature m in Members)
            if (m.Alive && !m.Removed) (m.ProvokedBy, m.ProvokedAt) = (by, w.Time);
    }

    public void Alarm(Vector3 threat, float now)
    {
        if (!Alarmed)
        {
            Alarms++;
            GoalAt = -999f; // (where to run is picked afresh)
            // Every member takes it in on its next step; how soon it acts is its own (Reaction).
            foreach (Creature m in Members) m.ThinkEvery = 0f;
        }
        Alarmed = true;
        AlarmedAt = now;
        ThreatPos = threat;
    }
}

public enum PackPhase { Roam, Stalk, Surround, Engage, Retreat }

/// <summary>
/// A hunting pack: 3 to 6 predators that roam behind a leader and share one prey. They stalk
/// it together, spread round it, and while one feints from the front the others close from
/// the flanks. Their lunges are scheduled through the pack, so no two commit closer together
/// than the telegraph: you are never hit by several at once without warning. They break off
/// together if the leader falls or too many are hurt, and regroup later.
/// </summary>
public sealed class Pack
{
    public readonly List<Creature> Members = new();
    public Creature Leader;
    public PackPhase Phase = PackPhase.Roam;
    public float PhaseTime;
    public ITarget Prey;
    public Vector3 Home, Center;
    /// <summary>No new hunt before this time: a beaten pack regroups first.</summary>
    public float RestUntil = -999f;
    public Vector3 RetreatGoal;

    /// <summary>The side of the prey the pack came from (a yaw angle round it); the feinter holds it.</summary>
    public float FrontAngle;
    public Creature Feinter;
    /// <summary>Each member's place round the prey, as an angle offset from the front.</summary>
    public readonly Dictionary<Creature, float> Slots = new();

    /// <summary>The earliest moment the next member may commit to a lunge.</summary>
    public float NextCommitAt = -999f;
    public float UpdatedAt = -999f;

    public void SetPhase(PackPhase phase)
    {
        if (Phase == phase) return;
        Phase = phase;
        PhaseTime = 0f;
    }

    public int AliveCount
    {
        get
        {
            int n = 0;
            foreach (var m in Members) if (m.Alive && !m.Removed) n++;
            return n;
        }
    }

    /// <summary>Is any member winding up or mid-lunge? Only one at a time.</summary>
    public bool Busy(Creature except)
    {
        foreach (Creature m in Members)
            if (m != except && m.Alive && m.Phase is AttackPhase.Windup or AttackPhase.Lunge) return true;
        return false;
    }
}
