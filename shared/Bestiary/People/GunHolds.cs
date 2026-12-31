using Godot;

namespace Wildlife;

/// <summary>How a hand holds: round the grip, a finger on its trigger; open under a thing that lies on it; round a string; not at all; under a fore-end; round a foregrip; round a bow's riser.</summary>
public enum HandWay { Grip, Palm, String, None, Under, Post, Riser }

/// <summary>
/// How a gun is held, by the sleeper and by anyone else. Tenths of a metre in the gun's own frame, as the guns are drawn: the grip's
/// top the origin, <c>F</c> forward along the barrel, <c>Y</c> up.
/// The sleeper's second hand goes under what is <c>At</c> <c>F</c> along the gun (its underside at <c>Y</c>, half as wide as <c>Wide</c>, the
/// fingers up its far side as high as <c>High</c>), or round what stands upright there. Another's has to suit their own arms: it goes
/// as far along as they reach, from <c>Near</c> to <c>Far</c>, its fist's middle at <c>Lift</c>. A gun with no second hand
/// is held in one by everybody; one on the <see cref="HandWay.Palm"/> lies on it by its underside, <c>Y</c>.
/// </summary>
public readonly record struct GunHold(HandWay Right, HandWay Left = HandWay.None, float F = 0f, float Y = 0f, float Wide = 0f, float High = 0f,
    float Near = 2.4f, float Far = 3.2f, float Lift = 0.8f, string At = "fore-end")
{
    /// <summary>Whether a second hand goes on it.</summary>
    public bool Two => Left != HandWay.None;
}

/// <summary>Every drawn gun's hold in one table, by its row in shared/Arms/data/weapons.json: the sleeper's hands (the slice's GunHands), the rig's (<see cref="HumanRig"/>) and the tests all read it.</summary>
public static class GunHolds
{
    /// <summary>How far a long gun lies under the rig's line, m on a body of the usual size: the rig closes the right hand a hand's breadth under that line, and this puts the grip in it.</summary>
    public const float Low = 0.045f;

    /// <summary>
    /// The heavy hand drills, 0.95 m long and stout (owner, 30 Dec): the rear handle 5.5 cm ahead of the back plate, a rail along the left side
    /// from 0.05 of the length to 0.46. No item has it yet.
    /// </summary>
    public const string HeavyDrill = "heavy-drill";

    /// <summary>
    /// What is carried in two hands at the hip, by its name (<see cref="HoldKind.Hip"/>), as it is seen on a body: the left hand's rail runs <c>Wide</c> out to
    /// the left and <c>Lift</c> over the grip's top, from <c>Near</c> to <c>Far</c> along. (Apart from <see cref="Of"/>: the hands before the eye have today's drills in one.)
    /// </summary>
    public static GunHold AtHip(string name) => name == HeavyDrill
        ? new(HandWay.Grip, HandWay.Grip, Wide: 1.97f, Near: -0.09f, Far: 3.72f, Lift: 0.61f, At: "rail")
        : new(HandWay.Grip, HandWay.Grip, Wide: 0.55f, Near: 0.6f, Far: 1.6f, Lift: 0.5f, At: "casing");

    public static GunHold Of(string id) => id switch
    {
        "line-rifle" => new(HandWay.Grip, HandWay.Under, 2.5f, 0.33f, 0.22f, 0.34f),
        "pump-scattergun" => new(HandWay.Grip, HandWay.Under, 2.55f, 0.235f, 0.225f, 0.3f),
        "break-launcher" => new(HandWay.Grip, HandWay.Under, 2.3f, 0.37f, 0.4f, 0.4f, 1.9f, 2.4f, 0.5f),
        "shoulder-tube" => new(HandWay.Grip, HandWay.Post, 2.76f, 0.44f, 0.15f, 0f, 2.76f, 2.76f, -0.06f, "foregrip"),
        "stage-rifle" => new(HandWay.Grip, HandWay.Under, 1.5f, 0.16f, 0.2f, 0.34f),
        "fork-gun" => new(HandWay.Grip, HandWay.Under, 2.05f, 0.32f, 0.33f, 0.34f, 1.9f, 2.6f),
        "bend-rounds" => new(HandWay.Grip, HandWay.Under, 1.6f, 0.33f, 0.25f, 0.34f, 1.6f, 2.4f),
        "pressure-thrower" => new(HandWay.Grip, HandWay.Under, 1.6f, -0.4f, 0.6f, 0.34f, At: "bottles"), // (the sleeper's from under them, anyone else's fist round them and the heat sleeve over them)
        "ball-musket" => new(HandWay.Grip, HandWay.Under, 2.5f, 0.35f, 0.18f, 0.3f),
        "crank-crossbow" => new(HandWay.Grip, HandWay.Under, 2.3f, 0.27f, 0.18f, 0.3f),
        "beam-rifle" => new(HandWay.Grip, HandWay.Under, 1.95f, 0.33f, 0.25f, 0.34f),
        "wormspitter" => new(HandWay.Grip, HandWay.Under, 1.0f, 0.1f, 0.3f, 0.3f, 0.9f, 1f, 0.5f, "ribbed barrel"),
        "hunting-bow" => new(HandWay.String, HandWay.Riser, 0.12f, 0.3f, 0.2f, 0f, At: "riser"),
        "prox-mine" => new(HandWay.Palm, Y: -0.2f),
        _ => new(HandWay.Grip), // (a pistol, whose other hand closes round the first; and the hive, over the forearm of the one that holds it)
    };
}
