using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using Slice.Vessels;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>A display on a structure whose blocks change without a pause (EditedTest has the rest of what such a one shows).</summary>
public partial class DisplayTest
{
    /// <summary>A power display on the field rig's west wall.</summary>
    static void HangPower(Structure s)
    {
        var (at, b) = LivingTest.At(s, s.Catalogue.Type("display-power"), new Int3(1, 2, 1), LivingTest.Facing(Dir.PosX));
        Set(Building.Place(s, at, b, GalHack.Claims.Claim.Sleepers) == PlaceError.None, "a display won't hang");
    }

    IEnumerable<int> Edited(Playthrough play)
    {
        GD.Print("-- a base whose blocks change every tick --");
        FieldRig rig = FieldRig.Build(_game, play.FlatSpot(_game.Start, 30f, span: 12f));
        Vessel v = rig.Room;
        HangPower(v.Structure);
        v.ApplyEdits();
        _game.Survivor.PlaceAboard(v, rig.Local(4f, 0.55f, 1.6f));
        foreach (int x in _drive.Wait(90)) yield return x;
        StructurePower p = v.Power;
        Set(v.View.Powered && v.View.Displays.Any(), "no power, or no display");
        Int3 cell = new(0, 3, 3);
        Block whole = v.Structure.Get(cell);
        var off = new List<string>();
        int read = v.View.DisplayWork.Read, seconds = 0;
        foreach (float share in new[] { 0.3f, 0.8f, 0.5f, 0.9f, 0.4f, 0.7f })
        {
            p.ChargeMJ = p.CapacityMJ * share;
            foreach (int x in EditedTest.Editing(v, cell, whole, 30)) yield return x;
            double charge = p.ChargeMJ / p.CapacityMJ;
            float shows = v.View.Displays.Select(d => Of(d.Display, DisplayFigure.Charge)).FirstOrDefault(float.NaN);
            if (!(Math.Abs(shows - charge) <= 0.03)) off.Add($"set to {share:P0}: shows {shows:P0}, it is {charge:P0}");
            foreach (int x in EditedTest.Editing(v, cell, whole, 30)) yield return x;
            seconds++;
        }
        double often = (v.View.DisplayWork.Read - read) / (double)seconds;
        Check(off.Count == 0 && often is >= 3 and <= 4, $"its blocks changing every tick, its display follows its bank, told no oftener than four times a second ({often:F2}): {string.Join("; ", off.DefaultIfEmpty("all"))}");
        _game.Zone.Remove(v);
        // Well away from the hollows its rooms were dug into, which a sleeper can't walk out of (587146207319706425), nor across to the ship a later part boards (9097669434622052427).
        _game.Survivor.PlaceOutside((play.FlatSpot(_game.Start, 110f, span: 6f) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(60)) yield return x;
    }
}
