using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using Godot;
using PlanetSurface.Skies;
using Slice.Orbit;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class WarpTest
{
    /// <summary>
    /// What a warp's wind-up asks (owner, 21 Dec): a T1 held still and pointed at where it goes all through its wind-up; a T2 may fly
    /// on, still pointed, and winds up in half the time. A T1 moved, or either turned off its target, stops as J does, nothing burnt,
    /// the visor saying why. No world is out of a T1's reach: it warps to the farthest round the star.
    /// </summary>
    IEnumerable<int> WindUp()
    {
        GD.Print("-- the wind-up --");
        Orbiter far = Model.Bodies.Where(b => b.Parent == Model.Star && b.Kind != OrbiterKind.Belt && b != Model.Home).OrderByDescending(b => b.Orbit).FirstOrDefault();
        if (far == null) { new Wanted("world round the star besides home to warp to").Lacked(_game.World.ToString()); yield break; }
        _ship.Storage.Add("warp-cell", 30); // STAGING: the wind-up's warps paid for beside the trip's
        GD.Print($"  (setup: 30 more warp cells in the Skiff's hold for the wind-up's warps, {_ship.Storage.Count("warp-cell")} in all)");
        string said = null;
        void Heard(string text, Color _) => said = text;
        _game.Said += Heard;

        IEnumerable<int> Nudged()
        {
            _game.Controls.Hold(Key.W);
            for (int i = 0; i < 180; i++) yield return 0;
        }
        foreach (int x in Spoilt(far, Nudged, "NOT STILL", "a T1 is nudged forward", () => said, s => said = s)) yield return x;
        foreach (int x in Spoilt(far, () => TurnAway(far), "NOT POINTED", "a T1 is turned off its target", () => said, s => said = s)) yield return x;

        // A T1 turned onto its target by the pilot at the stick, as a player does, then let go and held still: it winds up and goes, to
        // the farthest world round the star. A turn, then a touch more once it has settled, as a pilot trims onto a mark.
        Harness.Charge(_ship);
        for (int k = 0; k < 2; k++)
        {
            foreach (int x in _pilot.TurnTo(_ship, Toward(far), TopFor(Toward(far)))) yield return x;
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(60)) yield return x;
        }
        float settled = Mathf.RadToDeg(Forward(_ship).AngleTo(Toward(far))), drift = _ship.Body.InParentVelocity.Length();
        WarpRoute route = Flight.Route(far);
        int cells = _ship.Storage.Count("warp-cell"), riders = _ship.Zone.Physics.Bodies.Count(b => b.Frame == _ship.Body);
        string no = Flight.Warp(far);
        Jump j = Flight.Jumping;
        int t1 = 0;
        if (no == null) for (; t1 < 60 * 60 && j.Now == Jump.Stage.Spool; t1++) yield return 0;
        if (no == null) foreach (int x in Harness.Jumping(j)) yield return x;
        foreach (int x in _drive.Wait(90)) yield return x;
        foreach (int x in UntilParked()) yield return x;
        Check(no == null && j.Now == Jump.Stage.Done,
            $"a T1 turned onto its target at the stick ({settled:F1}° off once let go, {drift:F2} m/s), held still, winds up in {t1 / 60f:F1} s and warps to {route.Name}, the farthest world round the star, {route.Au:F1} AU off ({no ?? j.Now.ToString()}{(j?.Trouble != null ? ", " + j.Trouble : "")})");
        if (no != null || j.Now != Jump.Stage.Done) { _ok = false; _game.Said -= Heard; yield break; }
        Arrived(j, route, cells, riders);

        // A T2 fitted beside the T1, and a second capacitor: the quickest drive fitted sets the wind-up, and the spool draws every warp
        // drive's power through it (a jump needs its whole charge stored, decisions). The T1 stays, since what hangs on it would come off with it.
        // As many capacitors beside it as give the spool's whole draw at once (it runs at the share of its draw the bank gives).
        Int3? t2At = FitBeside("warp-drive-t2");
        var banks = new List<Int3>();
        double DriveMW() => _ship.Power.SpoolMJ(Spaceflight.WarpDrive) / Math.Max(_ship.Power.SpoolSeconds(Spaceflight.WarpDrive), 1e-6);
        while (t2At != null && banks.Count < 6 && (_ship.Power.BankMW < DriveMW() * 1.15 || _ship.Power.CapacityMJ < _ship.Power.SpoolMJ(Spaceflight.WarpDrive)) && FitBeside("capacitor-t2") is Int3 c)
            banks.Add(c);
        Int3? bank = banks.Count > 0 ? banks[0] : null;
        void PutBack()
        {
            foreach (Int3 c in Enumerable.Reverse(banks).Concat(new[] { t2At }.OfType<Int3>())) Building.Remove(_ship.Structure, c, null);
            _ship.ApplyEdits();
            GD.Print($"  (the T2 and the {banks.Count} capacitors taken off: the wind-up {_ship.Power.SpoolSeconds(Spaceflight.WarpDrive):F0} s, {_ship.Power.CapacityMJ:F0} MJ for its {_ship.Power.SpoolMJ(Spaceflight.WarpDrive):F0})");
        }
        double spool = _ship.Power.SpoolSeconds(Spaceflight.WarpDrive);
        Check(t2At != null && bank != null && _ship.Power.Fitted("warp-drive-t2") && _ship.Power.Fitted("warp-drive-t1")
              && spool == _game.Zone.Data.Power.Drives[Spaceflight.WarpDrive].Spools.GetValueOrDefault("warp-drive-t2") && _ship.Power.CapacityMJ >= _ship.Power.SpoolMJ(Spaceflight.WarpDrive) && _ship.Power.BankMW >= DriveMW(),
            $"setup: a T2 warp drive fitted at {t2At} beside the T1, {banks.Count} more capacitors beside them; the wind-up {spool:F0} s ({_ship.Power.CapacityMJ:F0} MJ for its {_ship.Power.SpoolMJ(Spaceflight.WarpDrive):F0}, the bank giving {_ship.Power.BankMW:F0} MW for the drives' {DriveMW():F0})");
        if (t2At == null || bank == null) { PutBack(); _ok = false; _game.Said -= Heard; yield break; }

        // Flown on as it winds up, pointed: it goes, in half the time.
        foreach (int x in _drive.Harness.WarpSpeed(_ship, Model.Home)) yield return x;
        route = Flight.Route(Model.Home);
        cells = _ship.Storage.Count("warp-cell");
        no = Flight.Warp(Model.Home);
        j = Flight.Jumping;
        int t2 = 0;
        float fastest = 0f, slowest = float.MaxValue;
        double least = 1;
        if (no == null)
        {
            // Pushed forward half a second, then cruising on at that speed as it winds up (full thrust all through would share the
            // bank's supply with the spool, and the spool runs at the supply: StructurePower.TickDrive).
            _game.Controls.Hold(Key.W);
            for (; t2 < 60 * 60 && j.Now == Jump.Stage.Spool; t2++)
            {
                if (t2 == 30) { _game.Controls.Tap(Key.C); _game.Controls.ReleaseAll(); }
                yield return 0;
                fastest = MathF.Max(fastest, _ship.Body.InParentVelocity.Length());
                if (t2 > 30) (least, slowest) = (Math.Min(least, _ship.Power.Supply), MathF.Min(slowest, _ship.Body.InParentVelocity.Length()));
            }
            _game.Controls.ReleaseAll();
            if (_ship.Flight.State.Cruise) foreach (int x in _drive.Tap(Key.C)) yield return x;
            foreach (int x in Harness.Jumping(j)) yield return x;
        }
        foreach (int x in _drive.Wait(90)) yield return x;
        foreach (int x in UntilParked()) yield return x;
        Check(no == null && j.Now == Jump.Stage.Done && slowest > 2f && Math.Abs(t2 / (double)t1 - 0.5) < 0.1,
            $"a T2 flown on as it winds up, pointed, cruising at {slowest:F1} m/s or more, warps to {route.Name}, its wind-up {t2 / 60f:F1} s, half the T1's {t1 / 60f:F1} s ({no ?? j.Now.ToString()}{(j?.Trouble != null ? ", " + j.Trouble : "")}; the supply at least {least:P0})");
        if (no != null || j.Now != Jump.Stage.Done) { PutBack(); _ok = false; _game.Said -= Heard; yield break; }
        Arrived(j, route, cells, riders);

        foreach (int x in Spoilt(far, () => TurnAway(far), "NOT POINTED", "a T2 is turned off its target", () => said, s => said = s)) yield return x;
        _game.Said -= Heard;
        PutBack(); // the trip goes on with the T1
    }

    /// <summary>A warp started pointed and still, then <paramref name="spoil"/> run as it winds up: it must stop for <paramref name="want"/>, nothing burnt.</summary>
    IEnumerable<int> Spoilt(Orbiter to, Func<IEnumerable<int>> spoil, string want, string what, Func<string> heard, Action<string> hear)
    {
        foreach (int x in _drive.Harness.WarpSpeed(_ship, to)) yield return x;
        int cells = _ship.Storage.Count("warp-cell");
        hear(null);
        string no = Flight.Warp(to);
        Jump j = Flight.Jumping;
        if (no == null)
        {
            for (int i = 0; i < 60 && j.Now == Jump.Stage.Spool; i++) yield return 0;
            using IEnumerator<int> doing = spoil().GetEnumerator();
            for (int i = 0; i < 60 * 8 && j.Now == Jump.Stage.Spool && doing.MoveNext(); i++) yield return 0;
        }
        _game.Controls.ReleaseAll();
        for (int i = 0; i < 60 * 8 && _ship.Body.InParentVelocity.Length() > 0.3f; i++) yield return 0; // (flight assist brakes it)
        Check(no == null && j.Now == Jump.Stage.Cancelled && j.Trouble == want && _ship.Storage.Count("warp-cell") == cells && heard() == $"WARP STOPPED · {want}",
            $"the wind-up stops as J does when {what}: {j?.Now.ToString() ?? no} ({j?.Trouble}), {cells - _ship.Storage.Count("warp-cell")} warp cells burnt, the visor saying {heard() ?? "nothing"}");
    }

    /// <summary>A block fitted on the Skiff's back beside what is there, as the drive was.</summary>
    Int3? FitBeside(string id)
    {
        Structure s = _ship.Structure;
        var cat = _game.Zone.Data.Catalogue;
        (Int3 lo, Int3 hi) = Bounds(s);
        foreach (Int3 p in from y in Enumerable.Range(1, hi.Y + 1) from z in Enumerable.Range(lo.Z, hi.Z - lo.Z + 1) from x in Enumerable.Range(lo.X - 2, hi.X - lo.X + 4)
                           orderby -y, z, x select new Int3(x, y, z))
            if (!s.Has(p) && s.Has(p + new Int3(0, -1, 0)) && Building.Place(s, p, Building.Make(s, cat.Type(id)), Claim.None) == PlaceError.None)
            {
                _ship.ApplyEdits();
                return p;
            }
        return null;
    }
}
