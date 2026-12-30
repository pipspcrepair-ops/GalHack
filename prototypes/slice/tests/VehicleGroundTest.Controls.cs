using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Slice.Vehicles;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The hover bike by the game's own keys, in Survival, after every other bike case (on the open ground they started on): given
/// into the bag (set-up, printed) and dragged onto the toolbar it is in hand as a vehicle; a click on the open ground sets it down
/// there and takes it from the pack; F gets on; it is fast; Alt held looks round without steering, and let go the view eases back
/// onto its heading; after a short ride F gets off beside it, the empty bike stops where it is left, and E at it picks it up again.
/// </summary>
public partial class VehicleGroundTest
{
    IEnumerable<int> ByTheKeys(Vector3 way)
    {
        var play = new Playthrough(_game);
        _game.Pack.Add("hover-bike", 1);
        GD.Print("  (set-up: a hover bike given)");
        int slot = Enumerable.Range(0, Slice.Items.PlayerInventory.ToolbarSlots).First(i => _game.Pack.Grid[i].IsEmpty);
        foreach (int x in play.ToToolbar("hover-bike", slot)) yield return x;
        foreach (int x in play.CloseMenu()) yield return x;
        foreach (int x in play.Select(slot)) yield return x;
        Check(_game.Pack.Hand == Slice.Items.HandKind.Vehicle, "Survival: the hover bike, on the toolbar and picked, is in hand as a vehicle");
        _game.Survivor.Yaw = YawOf(way);
        Vector3 feet = _game.Survivor.WorldFeet;
        foreach (int x in _drive.LookAt(_game.Zone.Grounds.NaturalAt(feet.X + way.X * 2.5f, feet.Z + way.Z * 2.5f), 6)) yield return x;
        // The shape key's table holds its looks: the racer's tile clicked, that is what is set down.
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        bool table = _game.Menu.Tiles.Visible;
        int tiles = table ? _game.Menu.Tiles.Pages.Sum(p => p.Tiles.Count) : 0;
        foreach (int x in _drive.ClickWidget("tile:b")) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(table && tiles == BikeModel.Styles.Length && !_game.Menu.Tiles.Visible && _game.Builder.BikeStyle == "b",
            $"Survival: the shape key opens a table of the hover bike's {tiles} looks, and a click picks the racer ('{_game.Visor.ItemLine()}')");
        int bikes = _game.Bikes.All.Count;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        HoverBike bike = _game.Bikes.All.Count == bikes + 1 ? _game.Bikes.All[^1] : null;
        Check(bike != null && _game.Pack["hover-bike"] == 0, $"Survival: a click on the open ground sets the hover bike down there and takes it from the pack ('{_game.Visor.ItemLine()}')");
        if (bike == null) yield break;
        Check(bike.Style == "b", $"Survival: the hover bike set down wears the look picked ({bike.Style})");
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        if (!Check(_game.Survivor.OnBike == bike, "Survival: F gets on the hover bike"))
        {
            _game.Bikes.Remove(bike);
            yield break;
        }

        // Flat out from a standstill along the way: under two seconds to near its top speed, as no walker goes.
        bool clear = !_game.Bikes.Blocked(bike.Position + Vector3.Up * 1.4f, way, 32f);
        Vector3 from = bike.Position;
        float top = 0f;
        _game.Controls.Hold(Key.W);
        for (int i = 0; i < 100; i++) { yield return 0; top = MathF.Max(top, bike.Speed); }
        _game.Controls.Hold(Key.W, false);
        float ran = new Vector2(bike.Position.X - from.X, bike.Position.Z - from.Z).Length();
        Check(clear ? top > 0.9f * HoverBike.MaxSpeed && ran > 20f : top > 9f && ran > 8f,
            $"Survival: the hover bike is fast: {top:F1} m/s, {ran:F0} m in under two seconds{(clear ? "" : " (no clear run along the way)")} (a walker sprints at {_game.Survivor.Legs.SprintSpeed:F1})");
        foreach (int x in Stop(bike)) yield return x;

        // Alt held: the rider looks round a quarter turn and the bike keeps its heading; let go, the view comes back onto it.
        _game.Controls.Modifiers.Add(Key.Alt);
        float heading = bike.Yaw;
        _game.Survivor.Yaw += MathF.PI / 2f;
        for (int i = 0; i < 30; i++) yield return 0;
        float kept = Mathf.RadToDeg(MathF.Abs(Mathf.Wrap(bike.Yaw - heading, -MathF.PI, MathF.PI)));
        Check(kept < 3f, $"Survival: Alt held, the rider looks round a quarter turn and the bike keeps its heading ({kept:F1}° off it)");
        _game.Controls.Modifiers.Remove(Key.Alt);
        for (int i = 0; i < 60; i++) yield return 0;
        float apart = Mathf.RadToDeg(MathF.Abs(Mathf.Wrap(bike.Yaw - _game.Survivor.Yaw, -MathF.PI, MathF.PI)));
        Check(apart < 3f, $"Survival: let go of Alt, the view eases back onto the bike's heading ({apart:F1}° apart after a second)");

        // A short ride, then F off: beside the bike, which stops where it is left; E at it puts it back in the pack. (Back over the ground it came along: on past it there may be an edge, and it was in the air when F was pressed.)
        bike.Yaw = _game.Survivor.Yaw = YawOf(-way);
        _game.Controls.Hold(Key.W);
        for (int i = 0; i < 60; i++) yield return 0;
        _game.Controls.Hold(Key.W, false);
        foreach (int x in _drive.Wait(90)) yield return x;
        float speedAtF = bike.Speed;
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        Check(_game.Survivor.OnBike == null && _game.Survivor.WorldFeet.DistanceTo(bike.Position) < 4f && !_game.Survivor.Body.Asleep,
            $"Survival: F again gets off, beside the hover bike ({_game.Survivor.WorldFeet.DistanceTo(bike.Position):F1} m from it)");
        Vector3 seat = bike.Seat;
        foreach (int x in _drive.LookAt(bike.Seat, 6)) yield return x;
        float slid = seat.DistanceTo(bike.Seat);
        Check(bike.Speed < 1f && slid < 0.8f, $"Survival: an empty hover bike stops where it is left: stepped off at {speedAtF:F1} m/s, {bike.Speed:F1} m/s a tenth of a second on, slid {slid:F2} m");
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        Check(!_game.Bikes.All.Contains(bike) && _game.Pack["hover-bike"] == 1, $"Survival: E at the hover bike picks it up again (bikes {_game.Bikes.All.Count}, in the pack {_game.Pack["hover-bike"]})");
        _game.Survivor.Dismount();
        if (_game.Bikes.All.Contains(bike)) _game.Bikes.Remove(bike);
        _game.Pack.Remove("hover-bike", _game.Pack["hover-bike"]); // the set-up's bike taken back: the pack as the cases after had it
    }
}
