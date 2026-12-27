using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using SurvivalVitals.Model;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The shower (T7.40; owner, 24 Dec: "Make the shower functional, too. When we use it, the shower animates for a moment and it instantly cleanses our
/// radiation."), through the real game: E at one, whichever way it stands and with no power anywhere, takes a sleeper's radiation to nothing on
/// that tick and nothing else with it; its water comes out of its rose, keeps to its stall, and is gone a moment later; it runs with nothing to wash
/// off too; one behind a wall or out of reach does nothing; and where the world still radiates, the sleeper's radiation climbs again from nothing.
/// With a window, pictures from its doorway (--dir=).
///
/// The shortcuts, printed: the wash house set down whole; the sleeper stood in it, their radiation set; the world's own radiation set for the last case.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ShowerTest.tscn
/// </summary>
public partial class ShowerTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    const double Dose = 10;

    Game.Game _game;
    Driver _drive;
    Vessel _v;
    Vitals Body => _game.Local.Suit.Vitals;

    /// <summary>The showers: each one's low corner, the way its front looks, where a user stands (feet), and what stands between, if anything.</summary>
    static readonly (string What, Int3 Low, Dir Front, N.Vector3 From, bool Works)[] Showers =
    {
        ("facing the door", new(-1, 1, 3), Dir.NegZ, new(-0.5f, 0.55f, 1.4f), true),
        ("turned a quarter", new(5, 1, -2), Dir.NegX, new(3.4f, 0.55f, -1.5f), true),
        ("behind a wall", new(-7, 1, 3), Dir.NegZ, new(-6.5f, 0.55f, 1.1f), false),
        ("out of reach", new(-1, 1, 3), Dir.NegZ, new(-0.5f, 0.55f, -0.8f), false),
    };

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        (_game, _drive) = (Play.Game, Play.Drive);
        Quiet(_game);
        Harness.TimeOfDay(_game.Zone, Harness.SunHour(_game.Zone) - 0.04); // (by day, for the pictures)
        _v = House();
        _game.Local.Body.PlaceAboard(_v, new N.Vector3(0f, 0.55f, 0f));
        foreach (int x in _drive.UntilSettled()) yield return x;

        foreach (var (what, low, front, from, works) in Showers)
        {
            Int3 cell = _v.Structure.AnchorOf(low);
            _v.Structure.TryGet(cell, out Block b);
            foreach (double dose in works ? new[] { Dose, 0 } : new[] { Dose })
            {
                foreach (int x in Stand(from, low, front)) yield return x;
                Body.Radiation = dose;
                string prompt = _game.UsePrompt();
                (double health, double food, double air) = (Body.Health, Body.Food, _game.Local.Suit.OxygenShare);
                double had = Body.Radiation;
                // One press of E, watched tick by tick: the radiation on the tick the water starts (or at the end, if none does).
                double at = -1;
                int began = -1, t = 0;
                foreach (int x in _drive.Tap(Key.E))
                {
                    t++;
                    if (began < 0 && Water(cell) is { } w && w.Running) (began, at) = (t, Body.Radiation);
                    yield return x;
                }
                if (began < 0 && Water(cell) is { Running: true }) (began, at) = (t, Body.Radiation);
                if (!works)
                {
                    foreach (int x in _drive.Wait(20)) yield return x;
                    Check(prompt != "E  Shower" && Water(cell) == null && Body.Radiation > dose - 1.5, $"a shower {what} does nothing (\"{prompt}\", {Body.Radiation:F1} RAD left of {dose:F0}, {(Water(cell) == null ? "dry" : "running")})");
                    continue;
                }
                bool same = Math.Abs(Body.Health - health) < 0.5 && Math.Abs(Body.Food - food) < 0.5 && Math.Abs(_game.Local.Suit.OxygenShare - air) < 0.02;
                Check(prompt == "E  Shower" && began > 0 && at < 0.05 && same,
                    $"E at a shower washes the radiation off at once and touches nothing else ({what}: \"{prompt}\", {had:F1} RAD before, {at:F2} as the water starts; health {health:F1} to {Body.Health:F1}, food {food:F1} to {Body.Food:F1}, air {air:P0} to {_game.Local.Suit.OxygenShare:P0})");
                if (began < 0) continue;

                // The water: where it comes out, how far it strays, how long it runs.
                float off = FromRose(cell, b, Water(cell).Position), stray = 0;
                string way = "";
                int ran = 0, there = 0, seen = 0;
                for (int i = 0; i < 60 * 6 && Water(cell) is { } w; i++, there++)
                {
                    if (w.Running) ran++;
                    if (i > 30 && i % 10 == 0) { var (far, to) = Stray(cell, b, w); if (far > stray) (stray, way) = (far, to); seen++; }
                    if (i == 60 && dose > 0) foreach (int x in Picture(what, from, low, front, "on")) yield return x;
                    yield return 0;
                }
                float runs = ran / 60f, gone = there / 60f;
                yield return 0; // (taken out at the end of the tick)
                Check(off < 0.03f && seen > 3 && stray <= 0.005f, $"the water comes out of the shower's rose and keeps to its stall ({what}: {off * 100:F1} cm from the rose, {stray * 100:F1} cm past the stall at most {way} in {seen} looks)");
                Check(runs is > 1.7f and < 2.3f && gone < 3.5f && Water(cell) == null && !_v.Drawn.GetChildren().OfType<ShowerWater>().Any(),
                    $"it runs about two seconds and nothing of it is left ({what}, {dose:F0} RAD to wash off: ran {runs:F1} s, gone after {gone:F1} s)");
                if (dose > 0) foreach (int x in Picture(what, from, low, front, "off")) yield return x;
            }
        }

        // Where the world still radiates: washed off, then climbing again from nothing.
        var climate = _game.Zone.Data.Rules.Climate;
        string kind = _game.Zone.Planet.Spec.Archetype.ToString();
        bool hadIt = climate.RadiationByArchetype.TryGetValue(kind, out double was);
        climate.RadiationByArchetype[kind] = Dose;
        GD.Print($"  (set-up: the world's own radiation made {Dose:F0} RAD)");
        var one = Showers[0];
        foreach (int x in Stand(one.From, one.Low, one.Front)) yield return x;
        Body.Radiation = Dose;
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        double low0 = Body.Radiation;
        foreach (int x in _drive.Wait(60)) yield return x;
        double after = Body.Radiation;
        Check(low0 < 1 && after > low0 + 0.05 && after < Dose, $"where the world still radiates, it climbs again from nothing ({low0:F2} RAD after the shower, {after:F2} a second later, {Dose:F0} round it)");
        if (hadIt) climate.RadiationByArchetype[kind] = was; else climate.RadiationByArchetype.Remove(kind);
        _game.QueueFree();
        yield return 0;
    }

    ShowerWater Water(Int3 cell) => _v.Drawn.GetChildren().OfType<ShowerWater>().FirstOrDefault(w => w.Cell == cell && !w.IsQueuedForDeletion());

    /// <summary>The middle of a shower's stall, from its low corner.</summary>
    static N.Vector3 Middle(Int3 low) => new(low.X + 0.5f, low.Y + 1f, low.Z + 0.5f);

    IEnumerable<int> Stand(N.Vector3 from, Int3 low, Dir front)
    {
        _game.Local.Body.PlaceAboard(_v, from);
        foreach (int x in _drive.Wait(20)) yield return x;
        foreach (int x in _drive.LookAt(_v.ToWorld(Middle(low) - front.Normal() * 0.6f), 20)) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>How far a point (the structure's frame, m) is from the middle of the shower's rose as it is drawn: the lowest face looking down over head height.</summary>
    float FromRose(Int3 cell, Block b, Vector3 at)
    {
        Structure s = _v.Structure;
        float best = float.MaxValue;
        foreach (Part part in s.LookOf(b).Parts.Concat(s.LookOf(b).Detail))
            foreach (var face in part.Shown ?? part.Polygons)
            {
                Vector3[] pts = face.Points.Select(p => { N.Vector3 q = s.PointOf(cell, b, new N.Vector3(p.X, p.Y, p.Z)) * s.Grid.CellSize; return new Vector3(q.X, q.Y, q.Z); }).ToArray();
                if (pts.Length < 6 || pts.Max(p => p.Y) - pts.Min(p => p.Y) > 0.002f || pts[0].Y < cell.Y + 0.8f) continue; // (a round face, level, high up)
                Vector3 mid = pts.Aggregate(Vector3.Zero, (a, p) => a + p) / pts.Length;
                best = Math.Min(best, mid.DistanceTo(at));
            }
        return best;
    }

    /// <summary>How far any drop of its water is past the stall's own box now, m.</summary>
    (float Far, string Way) Stray(Int3 cell, Block b, ShowerWater w)
    {
        var cells = _v.Structure.CellsOf(cell, b).ToList();
        var lo = new Vector3(cells.Min(c => c.X) - 0.5f, cells.Min(c => c.Y) - 0.5f, cells.Min(c => c.Z) - 0.5f);
        var hi = new Vector3(cells.Max(c => c.X) + 0.5f, cells.Max(c => c.Y) + 0.5f, cells.Max(c => c.Z) + 0.5f);
        (float Far, string Way) worst = (0, "");
        foreach (CpuParticles3D drops in w.GetChildren().OfType<CpuParticles3D>())
        {
            Aabb box = w.Transform * drops.Transform * drops.CaptureAabb();
            Vector3 under = lo - box.Position, over = box.End - hi;
            foreach (var (far, way) in new[] { (under.X, "to port"), (under.Y, "below"), (under.Z, "to the bow"), (over.X, "to starboard"), (over.Y, "above"), (over.Z, "to the stern") })
                if (far > worst.Far) worst = (far, $"{drops.Name} {way}");
        }
        return worst;
    }

    /// <summary>A picture from the doorway of the stall, when there is a window: standing back a little, the whole stall in sight.</summary>
    IEnumerable<int> Picture(string what, N.Vector3 from, Int3 low, Dir front, string name)
    {
        if (Arg("dir") is not string dir || DisplayServer.GetName() == "headless") yield break;
        // (A step to the side, clear of the door's own post.)
        N.Vector3 way = front.Normal();
        _game.Local.Body.PlaceAboard(_v, from + new N.Vector3(way.Z, 0, -way.X) * 0.55f);
        foreach (int x in _drive.LookAt(_v.ToWorld(Middle(low) + new N.Vector3(0, 0.1f, 0)), 3)) yield return x;
        Error err = GetViewport().GetTexture().GetImage().SavePng($"{dir}/shower-{what.Split(' ')[0]}-{name}.png");
        _game.Local.Body.PlaceAboard(_v, from);
        GD.Print(err == Error.Ok ? $"  shot shower-{what.Split(' ')[0]}-{name}" : $"  could not save it: {err}");
    }

    /// <summary>A wash house open to the sky with no power in it at all: a core, three showers, each with a wall to its back and one to its tiled side, and a wall before one of them.</summary>
    internal static Structure HouseOf(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Wash house", Mode = CoreMode.Base };
        for (int x = -8; x <= 7; x++)
        for (int z = -4; z <= 5; z++)
        for (int y = 0; y <= 3; y++)
            if (y == 0 || z == 5 || x == 7 || (z == 2 && x <= -4)
                || (z >= 3 && x is (-5 or 1)) || (z == -3 && x >= 5)) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-8, 1, -4), Building.Make(s, cat.CoreType), Claim.Sleepers);
        foreach (var (low, front) in Showers.Select(w => (w.Low, w.Front)).Distinct())
        {
            var (a, b) = LivingTest.At(s, cat.Type("shower"), low, LivingTest.Facing(front));
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"set-up: the shower at {low}: {why}");
        }
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>The wash house (<see cref="HouseOf"/>) set down by the start.</summary>
    Vessel House()
    {
        Structure s = HouseOf(_game.Zone.Data.Catalogue);
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), Up(Play.FlatSpot(_game.Start + new Vector3(-45f, 0f, 0f), 0f, span: 10f)), 0f);
        GD.Print($"  (set-up: {v.Name} set down whole, no generator and no capacitor in it: powered {v.Powered})");
        return v;
    }

    static N.Vector3 Up(Vector3 p) => new(p.X, p.Y + 4f, p.Z);
}
