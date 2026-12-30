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

    /// <summary>
    /// How far it is from the middle of a body to what stands before it at chest height, across its breadth, m. Nothing they hold goes
    /// into it (<see cref="Wildlife.HumanRig"/>). None while they sit or ride.
    /// </summary>
    static float RoomBefore(Survivor s)
    {
        if (s.Seated != null || s.OnBike != null || s.HeldIn != null) return 0f;
        Vector3 up = s.WorldUp(), ahead = MathX.Forward(MathX.ThenLocal(s.WorldViewFrame, MathX.Yaw(s.Yaw))).ToGodot(), chest = s.WorldOn(1.2f), right = ahead.Cross(up);
        float room = RoomLooked;
        for (int i = -1; i <= 1; i++)
            if (s.Zone.Look(chest + right * (0.25f * i), ahead, room, Mask.Solid, out LookHit hit, s.Aboard)) room = MathF.Max(0.01f, hit.Distance);
        return room;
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
