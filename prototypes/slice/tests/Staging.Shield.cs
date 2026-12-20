using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Structures;
using Godot;
using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using Slice.Vessels;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// --view=shield: the shield bubbles (F32) as they look. <see cref="BarTest.Rig"/>'s vessel on real ground with a T1 generator on its deck:
/// its bubble growing (1 and 2), whole (3) and struck (4) by day, from inside by day (5), whole (6) and struck (7) by night, and going as
/// its generator fries (8). Then a long keel in the air with two, a gap between them (9).
/// --dir=DIR is the folder.
/// </summary>
public sealed partial class Staging
{
    /// <summary>(The galaxy clock runs: a shield fills by it.)</summary>
    IEnumerable<int> ShieldView()
    {
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        Harness.TimeOfDay(_game.Zone, Num("time", 0.45));
        string dir = _args.GetValueOrDefault("dir", "shield");
        Directory.CreateDirectory(dir);
        _game.Visor.Visible = false;
        _game.Pack.Selected = 8; // an empty hand
        Vector3 site = Play.FlatSpot(_game.Survivor.WorldFeet, 40f, span: 34f);
        Fell(site, 34f);
        _game.Survivor.PlaceOutside((site + new Vector3(14f, 2f, 10f)).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        Vessel v = BarTest.Rig(_game, site, 0f, out _);
        Structure s = v.Structure;
        v.SetSystem(StructureBar.Shields, false);
        BlockType shield = s.Catalogue.Type("shield-t1");
        foreach (Int3 cell in (from x in Enumerable.Range(-3, 7) from z in Enumerable.Range(-3, 7) select new Int3(x, 1, z)).OrderBy(c => c.X * c.X + c.Z * c.Z))
            if (Building.Place(s, cell, Building.Make(s, shield), GalHack.Claims.Claim.None) == PlaceError.None) break;
        v.ApplyEdits();
        v.Storage.Add("fold-crystal", 4);
        foreach (int x in _drive.Wait(30)) yield return x;

        Vector3 centre = v.ToWorld(v.Power.Bubbles[0].Centre);
        Vector3 stand = centre + new Vector3(17f, 0f, 15f);
        foreach (int x in StandAndLook(stand, centre)) yield return x;
        v.SetSystem(StructureBar.Shields, true);
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "1-growing.png"))) yield return x;
        foreach (int x in _drive.Wait(50)) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "2-growing.png"))) yield return x;
        foreach (int x in _drive.Wait(150)) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "3-whole.png"))) yield return x;
        foreach (int x in Hit(v, stand, centre, "4-struck")) yield return x;

        Vector3 deck = v.ToWorld(new System.Numerics.Vector3(2f, 1f, 2f) * s.Grid.CellSize);
        foreach (int x in StandAndLook(deck, deck + new Vector3(10f, 1.5f, 8f))) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "5-inside.png"))) yield return x;

        Harness.TimeOfDay(_game.Zone, 0.0);
        foreach (int x in StandAndLook(stand, centre)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "6-night.png"))) yield return x;
        foreach (int x in Hit(v, stand, centre, "7-night-struck")) yield return x;
        ShieldBubble last = v.Power.Bubbles[0];
        v.Hits.Absorb(last, (float)last.Block.Hp + 1f, (centre + (stand - centre).Normalized() * 8f).ToNumerics());
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "8-fried.png"))) yield return x;
        _game.Zone.Remove(v);

        Harness.TimeOfDay(_game.Zone, Num("time", 0.45));
        Vector3 up = site + Vector3.Up * 26f;
        Vessel keel = PowerTest.Keel(_game, up, 40, ("shield-t1", 4), ("shield-t1", 34));
        foreach (int x in _drive.Wait(240)) yield return x;
        Vector3 middle = keel.ToWorld(new System.Numerics.Vector3(0f, 0f, 19f));
        foreach (int x in StandAndLook(new Vector3(middle.X + 30f, site.Y, middle.Z), middle)) yield return x;
        foreach (int x in Shot(Path.Combine(dir, "9-two.png"))) yield return x;

        IEnumerable<int> Hit(Vessel of, Vector3 eye, Vector3 at, string name)
        {
            // Where the line from the eye to the craft goes into the bubble, and one beside it a moment after.
            ShieldBubble b = of.Power.Bubbles[0];
            foreach (Vector3 aside in new[] { new Vector3(-1.5f, 1.5f, 1f), new Vector3(1.5f, 2.5f, -1.5f) })
            {
                System.Numerics.Vector3 from = (eye + Vector3.Up * 1.6f).ToNumerics(), to = (at + aside).ToNumerics();
                if (Shields.At(of, b).Enters(from, to, out float share)) of.Hits.Absorb(b, 160f, System.Numerics.Vector3.Lerp(from, to, share));
                foreach (int x in _drive.Wait((int)Num("gap", 10))) yield return x;
            }
            foreach (int x in _drive.Wait(4)) yield return x;
            foreach (int x in Shot(Path.Combine(dir, name + ".png"))) yield return x;
        }
    }
}
