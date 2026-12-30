using System;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Items;
using Slice.Surface;
using SurvivalVitals.Model;
using Wildlife;
using Progress = Slice.Items.Progress;

namespace Slice.Player;

/// <summary>
/// One sleeper (ARCHITECTURE.md rule 4): one of the game's list of up to four, each acted for in its own right. It owns its body
/// (<see cref="Body"/>, today's <see cref="Survivor"/>: left behind at death, a new one given at respawn), its suit, pack and
/// progress, its respawn choices, the container it has open, how creatures see it (<see cref="Target"/>) and a Husk's hold on it.
/// <see cref="Hurt"/> is the one way it takes harm. Simulation takes the sleeper it acts for; only the view (camera, visor, menus,
/// sound) reads which one is the local sleeper.
/// </summary>
public sealed class Sleeper : IDamageSink
{
    public Survivor Body { get; private set; }

    /// <summary>
    /// Their ID (ARCHITECTURE.md 4), made in play in the world they woke on (<see cref="Slice.Game.Game.AddSleeper"/>): their ledger
    /// record's, and what a shot they fire names them by. Kept as others come and go, and across deaths and worlds.
    /// </summary>
    public ulong Id { get; init; }

    /// <summary>Their number: their start pod's in its row (1 to 4), what the counted marks on their locker show (no numeral).</summary>
    public int Number { get; init; }

    /// <summary>The stream their rounds spread by, theirs alone (seeded from the world they woke on and who they are).</summary>
    public Rng Spread { get; init; }
    public Suit Suit { get; }
    public PlayerInventory Pack { get; }
    public Progress Progress { get; }
    public SleeperTarget Target { get; }
    public RespawnChoices Respawn { get; }
    /// <summary>Their weapons in hand, magazines and all: theirs wherever they go.</summary>
    public Slice.Arms.HeldGuns Guns { get; }
    /// <summary>Their suit's ore scanner: the nearest deposits round them, in the world they are in (what they find is theirs).</summary>
    public DepositFinder Deposits { get; } = new();

    /// <summary>The container open beside their bag (E on it), or null.</summary>
    public Slice.Game.OpenContainer Opened;

    /// <summary>Their death has been met (their corpse and bag left where they fell), and they wait to wake again.</summary>
    public bool Down;

    /// <summary>What they are seen to hold, set each tick (<see cref="HeldSight"/>), and how long it stays up yet with the trigger let go, s.</summary>
    public HeldSight Holds;
    public float UpFor;

    /// <summary>How far it is from their middle to a wall before them, m, while they hold something (0: not looked for): what they hold is kept out of it.</summary>
    public float Room;

    /// <summary>And what stands close to either side of them, looked for with it.</summary>
    public Wildlife.Beside Beside;

    /// <summary>And how high a roof is over their feet, m (0: none near).</summary>
    public float Roof;

    /// <summary>Their head torch is on: creatures see the light they carry.</summary>
    public bool Lamp;

    /// <summary>The destination they chose on the system map (its key), with a route line to it, or null (ARCHITECTURE.md 3: theirs).</summary>
    public string Destination;

    /// <summary>The star they picked on the galaxy map, marked in their sky by the visor, or -1.</summary>
    public int ChosenStar = -1;

    /// <summary>
    /// Connected to the game: an interest point, keeping the world they are in in play (ARCHITECTURE.md 2). True for every sleeper
    /// until root-fix task T3.3b builds logging off; one not connected holds no world.
    /// </summary>
    public bool Connected = true;

    public Sleeper(Survivor body, Suit suit, PlayerInventory pack, Progress progress, RespawnChoices respawn, Func<Vector3, bool> sheltered)
    {
        Suit = suit;
        suit.Wearer = this;
        Pack = pack;
        Progress = progress;
        pack.Storage.Changed += (id, n) => { if (n > 0) progress.Held(id); };
        Respawn = respawn;
        Guns = new Slice.Arms.HeldGuns(this);
        Target = new SleeperTarget(this, sheltered);
        Rebody(body);
    }

    /// <summary>Their body from now on (made at the start and at each respawn): its harm is theirs.</summary>
    public void Rebody(Survivor body)
    {
        Body = body;
        body.Body.DamageSink = this;
    }

    // ---- Harm ---------------------------------------------------------------------------------------

    /// <summary>Harm taken: health lost, its kind, where it came from (none: no one way, a hold's or a fall's), and the hazard's sign for the alerts, if any.</summary>
    public readonly record struct Harm(double Lost, double Share, DamageKind Kind, Vector3? From, string Sign);

    /// <summary>Every harm this sleeper takes (<see cref="Hurt"/>): the view hears the local sleeper's.</summary>
    public event Action<Harm> Hurts;

    /// <summary>
    /// The one way a sleeper takes harm: health off the suit (its armour applied) by the kind of harm, heard by the view as
    /// <see cref="Hurts"/>. <paramref name="from"/> is where it came from, none for a harm with no one way.
    /// </summary>
    public double Hurt(double amount, DamageKind kind, Vector3? from, string sign = null)
    {
        double lost = Suit.Hit(amount, kind);
        if (lost > 0) Hurts?.Invoke(new Harm(lost, lost / Suit.Sim.Data.Vitals.Health.Max, kind, from, sign));
        return lost;
    }

    /// <summary>
    /// The physics module's damage (its one formula, uncapped), as a share of the body's toughness, through <see cref="Hurt"/>.
    /// Landing from a fall the visor flashed for is a fall (suit armour and boots soften it, survival's own rule); anything else a hit.
    /// </summary>
    public float Take(Body body, float raw)
    {
        if (raw <= 0f || Suit.Dead) return 0f;
        double max = Suit.Sim.Data.Vitals.Health.Max;
        double lost = Hurt(raw / body.Integrity * max, Suit.Falling ? DamageKind.Fall : DamageKind.Hit, null);
        return (float)(lost / max * body.Integrity);
    }

    /// <summary>The creature that hurt them last (a blow, a hold), and the physics frame it did: if they die of it, it was its.</summary>
    public Creature HurtBy;
    public ulong HurtAt;

    // ---- A Husk's hold (wildlife's Seizing; the game plays it out: Game.Husks) -----------------------------

    /// <summary>The Husk holding them, if one is, and the sim it lives in.</summary>
    public Creature HeldBy;
    public WildSim HeldIn;
    /// <summary>How long it has held them, whether their helmet was open when it took them, and whether they were crouched.</summary>
    public float HeldFor;
    public bool OpenHelmet, CrouchedWhenSeized;
    /// <summary>How far through breaking a sealed-helmet hold they are, 0 to 1.</summary>
    public float Struggle;

    /// <summary>The worm mass whose worms have them by the legs and body this tick (Game.Husks' tangle), or null.</summary>
    public WormMass Worms;
}

/// <summary>A sleeper as wildlife sees them: where they stand (in the frame of the patch of their world that has them), where they look, how hurt they are.</summary>
public sealed class SleeperTarget : ITarget
{
    readonly Func<Vector3, bool> _sheltered;

    public SleeperTarget(Sleeper sleeper, Func<Vector3, bool> sheltered)
    {
        Sleeper = sleeper;
        _sheltered = sheltered;
    }

    public Sleeper Sleeper { get; }
    Survivor Body => Sleeper.Body;

    /// <summary>The sleeper a target is (as any sim sees them: the open country's, or a place's or cave's frame of them), or null.</summary>
    public static Sleeper Of(ITarget t) => (t is FrameTarget f ? f.Inner : t) is SleeperTarget s ? s.Sleeper : null;

    public string Name => "Sleeper";
    public Vector3 Position => Body.Zone.Wildlife.LocalOf(this, Body.WorldFeet);
    public Vector3 Forward => Body.WorldLook();
    public bool Crouched => Body.Crouched && OnFoot;
    public float Low => OnFoot ? Body.Low : 0f;
    public float Lamp => Sleeper.Lamp ? 1f : 0f;

    /// <summary>A gun in their hands (not a blow's weapon or bare fists): people read it, aimed at them, as a threat.</summary>
    public bool Drawn => OnFoot && Sleeper.Pack.Hand == HandKind.Weapon && Body.Zone.Data.Arms.OfItem(Sleeper.Pack.HandItem) is { Delivery: not GalHack.Arms.Delivery.Strike };

    public Health Health { get; } = new(100f);

    /// <summary>On foot and alive; aboard a vessel nothing can bite them, and nothing on the surface can reach them underground or under a place's roof.</summary>
    public bool Attackable => OnFoot && !_sheltered(Body.WorldFeet);

    /// <summary>On foot and alive, on the ground, a base or a craft's open deck (<see cref="Survivor.Afoot"/>): fair game for whatever lives where they are.</summary>
    public bool OnFoot => !Sleeper.Suit.Dead && Body.Afoot;
    public float ThreatScale => Body.Seated != null ? 2f : 1f;

    /// <summary>Wildlife keeps its own health scale (100); the suit's is the real one.</summary>
    public void Sync() => Health.Current = (float)(Sleeper.Suit.HealthShare * Health.Max);
}
