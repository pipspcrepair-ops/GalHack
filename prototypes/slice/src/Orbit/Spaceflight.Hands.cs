using System;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>What your hands and E do in space: claiming a wreck, its doors (the tool and weapons work as anywhere: <see cref="SleeperTool"/>).</summary>
public partial class Spaceflight
{
    /// <summary>A wreck was claimed by setting a core in it.</summary>
    public event Action<Vessel> Claimed;

    /// <summary>A wreck's door was forced open or shut.</summary>
    public event Action<Vessel, Int3, bool> DoorCycled;

    /// <summary>
    /// The hands in space and on another body (the game asks this first): a core item claims a wreck, and building waits for a later
    /// phase. False for what works the same anywhere: the tool, weapons, food, kits.
    /// </summary>
    public bool TakeHands(HandKind hand, bool pressed)
    {
        if (!Game.InOrbit && !OnOtherBody) return false;
        switch (hand)
        {
            case HandKind.Core:
                if (pressed) Claim();
                return true;
            case HandKind.Block or HandKind.Device or HandKind.Blueprint:
                if (pressed) Game.Say("NO BUILDING IN ORBIT", Tones.Caution);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The sleeper's look in their world.</summary>
    bool Look(float reach, Mask mask, out LookHit look) => Game.Local.Body.Zone.Look(Game.Local.Body, reach, mask, out look);

    // ---- Claiming ------------------------------------------------------------------------------

    /// <summary>
    /// A core item set into a wreck with no core claims it (design: any wreck with no core can be
    /// claimed by placing a core in it): any wreck takes the core. It becomes yours, a craft in
    /// Flight Mode, and its core's gravity holds you to its floor.
    /// </summary>
    void Claim()
    {
        string item = Game.Local.Pack.InHand.Item;
        if (!Look(Slice.Game.Game.UseReach + 1f, Mask.Hulls, out LookHit look) || look.Vessel == null)
        {
            Game.Say("NO WRECK BLOCK", Tones.Caution);
            return;
        }
        Vessel v = look.Vessel;
        Structure s = v.Structure;
        if (s.Core != null)
        {
            Game.Say($"{v.Name} · HAS A CORE", Tones.Caution);
            return;
        }
        N.Vector3 n = MathX.Unrotate(v.Body.Rotation, look.Normal.ToNumerics());
        N.Vector3 a = N.Vector3.Abs(n);
        Int3 face = a.X >= a.Y && a.X >= a.Z ? new Int3(Math.Sign(n.X), 0, 0) : a.Y >= a.Z ? new Int3(0, Math.Sign(n.Y), 0) : new Int3(0, 0, Math.Sign(n.Z));
        Int3 cell = new(look.Cell.X + face.X, look.Cell.Y + face.Y, look.Cell.Z + face.Z);
        Block core = Building.Make(s, Game.Zone.Data.Catalogue.Type("core"));
        PlaceError e = Building.Place(s, cell, core, GalHack.Claims.Claim.Sleepers);
        if (e != PlaceError.None)
        {
            Game.Say($"CORE WON'T SEAT · {e}", Tones.Caution);
            return;
        }
        Game.Local.Pack.Storage.Remove(item, 1);
        Game.Local.Pack.Grid.Reconcile();
        v.ApplyEdits();
        v.Claimed(inOrbit: true);
        Game.Zone.Sfx?.Play(PlanetSurface.Fx.Sfx.Sound.Place, look.Point, 0.7f, -2f);
        Game.Local.Progress.Earn(40, "wreck claimed");
        Game.Notices.Post(Slice.Ui.NoticeKind.Claimed, "CLAIMED", v.Name);
        Claimed?.Invoke(v);
    }

    // ---- E: doors ------------------------------------------------------------------------------

    /// <summary>E in space on a door (the game's aim found it): with no power it is forced open (or shut) by hand.</summary>
    public void ForceDoor(Vessel v, Int3 cell)
    {
        Building.Toggle(v.Structure, cell);
        v.ApplyEdits();
        bool open = v.Structure.Get(cell).Open;
        Game.Zone.Sfx?.Play(PlanetSurface.Fx.Sfx.Sound.Clank, v.ToWorld(StructureBridge.CellCenter(v.Structure, cell)), open ? 0.6f : 0.5f, -3f);
        DoorCycled?.Invoke(v, cell, open);
    }
}
