using System;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Slice.Items;
using Slice.Player;

namespace Slice.Game;

/// <summary>What each sleeper is seen to hold: set in the tick, from their own pack, trigger and stance; every figure is drawn from it.</summary>
public partial class Game
{
    /// <summary>
    /// The record of what a sleeper holds (<see cref="Sleeper.Holds"/>), <paramref name="trigger"/> held or not this tick. Up on the tick it is pressed, down
    /// <see cref="HeldSight.StaysUp"/> after it is let go. In a seat, on a bike, in a Husk's hold or a cryopod both hands are at something else; on a ladder
    /// they are until the trigger is pressed.
    /// </summary>
    void See(Sleeper who, HandKind hand, bool trigger, float dt)
    {
        who.UpFor = trigger ? HeldSight.StaysUp : MathF.Max(0f, who.UpFor - dt);
        Survivor s = who.Body;
        ItemDef item = null;
        if (who.Pack.HandItem is string id) Zone.Data.Items.TryGet(id, out item);
        string held = ItemModels.IsHeld(item) ? item.Id : hand is HandKind.Block or HandKind.Core or HandKind.Device or HandKind.Blueprint ? "" : null;
        bool climbs = s.Legs.Climb != GalHack.Physics.ClimbMode.None && !s.Legs.LetGo, up = who.UpFor > 0f;
        if (who.Suit.Dead || s.Seated != null || s.OnBike != null || s.HeldIn != null || who.HeldBy != null || climbs && !up) held = null;
        if (held == null) { who.UpFor = 0f; who.Holds = default; return; }
        who.Holds = new HeldSight(held, up, trigger && hand == HandKind.Tool && Tool.Firing, hand == HandKind.Weapon && who.Guns.InHand is { Loaded: 0 }, up ? s.Zone.Arms.AimPoint(who) : default, LampOf(hand));
    }

    /// <summary>How far ahead a wall is looked for, m: past the longest gun, held out.</summary>
    const float RoomLooked = 2f;

    /// <summary>How far off to either side, m.</summary>
    const float BesideLooked = 1.2f;

    /// <summary>How far a roof is looked for over the chest, m: past the longest gun, stood upright; and how far off the middle, m.</summary>
    const float RoofLooked = 1.6f, RoofAside = 0.35f, RoofAhead = 0.9f;

    /// <summary>
    /// How far it is from the middle of a body to what stands before it at chest height, across its breadth, m. Nothing they hold goes
    /// into it (<see cref="Wildlife.HumanRig"/>), nor into a wall beside them or a roof (how high it is over their feet, m; 0: none near). None while they sit or ride.
    /// </summary>
    static (float Ahead, Wildlife.Beside Beside, float Roof) RoomRound(Survivor s)
    {
        if (s.Seated != null || s.OnBike != null || s.HeldIn != null) return default;
        Vector3 up = s.WorldUp(), ahead = MathX.Forward(MathX.ThenLocal(s.WorldViewFrame, MathX.Yaw(s.Yaw))).ToGodot(), chest = s.WorldOn(1.2f), right = ahead.Cross(up);
        float room = RoomLooked;
        for (int i = -1; i <= 1; i++)
            if (s.Zone.Look(chest + right * (0.25f * i), ahead, room, Mask.Solid, out LookHit hit, s.Aboard)) room = MathF.Max(0.01f, hit.Distance);
        Wildlife.Beside beside = default;
        for (int k = 0; k < Wildlife.Beside.Ways; k++)
        {
            float a = Mathf.DegToRad(Wildlife.Beside.Degrees[k]);
            if (!s.Zone.Look(chest, ahead * MathF.Cos(a) + right * MathF.Sin(a), BesideLooked, Mask.Solid, out LookHit hit, s.Aboard)) continue;
            Vector3 to = -hit.Normal.Slide(up);
            if (to.LengthSquared() < 0.25f) continue; // (a floor or a roof)
            to = to.Normalized();
            float off = MathF.Max(0.01f, (hit.Point - chest).Dot(to)), front = to.Dot(ahead);
            float opens = 0f;
            if (front > 0.5f && room > off / front + 0.05f) // (it ends before the middle, which is free past it: the wall beside an opening, a ladder's rail)
                for (opens = 0.45f; opens > 0.27f && s.Zone.Look(chest + right * (opens * Wildlife.Beside.Side(k)), ahead, off / front + 0.2f, Mask.Solid, out _, s.Aboard);) opens -= 0.05f;
            beside[k] = new Vector4(to.Dot(right), front, off, opens);
        }
        // The roof over them, over what they hold to either side, and ahead (where no wall is nearer).
        float over = RoofLooked;
        static bool Free(Vector4 wall) => wall.Z <= 0f || wall.Z > RoofAside + 0.05f;
        foreach (Vector3 off in new[] { Vector3.Zero, Free(beside[2]) ? right : Vector3.Zero, Free(beside[3]) ? -right : Vector3.Zero, room > RoofAside + 0.05f ? ahead : Vector3.Zero })
            if (s.Zone.Look(chest + off * RoofAside, up, over, Mask.Solid, out LookHit hit, s.Aboard)) over = MathF.Max(0.01f, hit.Distance);
        if (room > RoofAhead + 0.05f && s.Zone.Look(chest + ahead * RoofAhead, up, over, Mask.Solid, out LookHit lintel, s.Aboard)) over = MathF.Max(0.01f, lintel.Distance); // (a doorway's lintel, over a bow drawn before it)
        return (room, beside, over < RoofLooked ? (chest - s.WorldFeet).Dot(up) + over : 0f);
    }

    /// <summary>The colour the lamps of what is in hand show, by what it is set to do (the hands before the eye show the same).</summary>
    public Color LampOf(HandKind hand) => hand == HandKind.Scanner ? (ScanWait > 0 ? new Color("ffb703") : new Color("2ec4b6"))
        : hand == HandKind.Plater ? new Color("2ec4b6")
        : hand == HandKind.Painter ? GalHack.Structures.Presentation.ChunkMesher.Rgb(Builder.Coat.IsLamp ? Builder.Coat.Lamp.Value.Color : Builder.Coat.Base)
        : hand != HandKind.Tool ? new Color("ffb703") : Tool.Mode == ToolMode.Repair ? ShotFx.RepairGreen : ShotFx.LightningBlue;

    /// <summary>
    /// Where the barrel or the head of what is in a sleeper's hands is drawn to end, as they are seen: the hands before the eye, or their figure's.
    /// Null when neither shows it.
    /// </summary>
    public Vector3? SeenMuzzle(Sleeper who) => who == Local && !(ThirdPerson || FixedCamera != null) ? Hands?.BarrelTip : CharacterModel.HeldOf(FigureOf(who))?.Muzzle;
}
