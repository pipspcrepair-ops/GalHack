using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What tools do to blocks, by whose they are (T7.55; owner, 23 Dec: "They damage blocks as side effect of what they are, they aren't
/// weapons"). A ship's drill and mining lasers, each held on a wall of one plating: a stranger's, a wreck's and
/// its own ship's in the way (owner, 22 Dec: "ours included no exception") all wear slowly, at the same pace, its own giving nothing for it, and so does a shield, while with a clear
/// line nothing of its own is harmed; the drill's bit is stopped by armour (owner, 23 Dec: "Drill should obey armour"). On a
/// fresh random world.
///
///   ../../.tools/godot/Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . res://tests/ToolHarmTest.tscn
/// Args: --seed=N --type=TYPE
/// </summary>
public partial class ToolHarmTest : FocusScene
{
    Game.Game _game;
    Driver _drive;

    protected override double WatchdogMinutes => 12;

    // ---- A ship's own tools ---------------------------------------------------------------------------------------------

    /// <summary>Hit points a second each part takes off a wall of this plating at full power; a drill's is what its armour and resistance let by.</summary>
    static float Expected(string tool, string plating)
    {
        float pace = tool switch { "drill-t1" => 9f, "mining-laser-t2" => 31.25f, _ => 78f };
        if (tool != "drill-t1") return pace;
        // (armour, share of a kinetic hit resisted; the bite 27 a pulse)
        var (armour, resist) = plating switch { "base-block" => (2f, 0.05f), "iron-plated" => (10f, 0.10f), "hardened-plated" => (25f, 0.45f), _ => (50f, 0.30f) };
        return pace * MathF.Max(0f, 27f - armour) * (1f - resist) / 27f;
    }

    static int Ahead()
    {
        for (int r = 0; r < 24; r++)
            if (Orientations.ToWorld(r, Dir.NegZ) == Dir.NegZ && Orientations.ToWorld(r, Dir.PosY) == Dir.PosY) return r;
        throw new InvalidOperationException("no rotation faces ahead");
    }

    /// <summary>A platform in the air with a tool on its front edge facing ahead (-z, turned by <paramref name="heading"/>), a bank behind it: its blades or lens at z = 0.</summary>
    internal static Vessel Rig(Game.Game game, string tool, Vector3 at, float heading, out string key)
    {
        Catalogue cat = game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Tool harm " + tool };
        BlockType t = cat.Type(tool);
        int rot = Ahead();
        Int3 size = Footprint.WorldSize(t, rot);
        for (int x = -4; x <= 4; x++) for (int z = 0; z <= size.Z + 15; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        var (min, _) = Footprint.Box(t, rot);
        s.Set(new Int3(-(size.X / 2), 1, 0) - min, Building.Make(s, t, null, rot));
        for (int x = 0; x < size.X; x++) for (int y = 1; y <= size.Y; y++) s.Set(new Int3(x - size.X / 2, y, size.Z), Building.Make(s, cat.Type("iron-plated"))); // (what a drill hangs from, at its back)
        s.SetCore(new Int3(-4, 1, size.Z + 8), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(3, 1, size.Z + 2), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(0, 1, size.Z + 6), Building.Make(s, cat.Type("container-t1")));
        s.Set(new Int3(-2, 1, size.Z + 10), Building.Make(s, cat.Type("capacitor-t4"))); // (a bank that gives any of these tools its whole draw)
        s.DirtyChunks.Clear();
        Vessel v = Vessel.SpawnBase(game.Zone, s, at.ToNumerics(), heading);
        v.Storage.Add("biofuel", 40);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        key = v.Bar.Functions.FirstOrDefault(f => f.Key == (tool == "drill-t1" ? "drills" : "lasers"))?.Key ?? throw new InvalidOperationException($"SET-UP MISS: the {tool} has no slot on its bar");
        return v;
    }

    /// <summary>A wall of a plating across the tool's line, two blocks off its face, on a floor that joins it to what it stands on.</summary>
    static readonly Int3[] Wall = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(1, 7).Select(y => new Int3(x, y, -2))).ToArray();

    static void Raise(Structure s, string plating)
    {
        for (int x = -3; x <= 3; x++) for (int z = -5; z < 0; z++) if (z <= -2 || s.Has(new Int3(x, 0, 0))) s.Set(new Int3(x, 0, z), Building.Make(s, s.Catalogue.Type("combat-plated")));
        foreach (Int3 c in Wall) s.Set(c, Building.Make(s, s.Catalogue.Type(plating)));
    }

    /// <summary>A powered deck in the air with a shield generator on it, nothing aboard to refill it with.</summary>
    static Structure Shielded(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Tool harm shield", Mode = CoreMode.Base };
        for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-3, 1, -3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(-3, 1, 3), Building.Make(s, cat.Type("generator-t1")));
        s.Set(new Int3(-3, 1, 1), Building.Make(s, cat.Type("container-t1")));
        s.Set(new Int3(-1, 1, -1), Building.Make(s, cat.Type("shield-t1")));
        CoreCraft.Bank(s, cat, new[] { new Int3(3, 1, -3), new Int3(3, 1, -1), new Int3(3, 1, 1), new Int3(3, 1, 3) });
        s.DirtyChunks.Clear();
        return s;
    }

    static float Hp(Structure s) => s.Blocks().Sum(b => b.block.Hp);

    protected override IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        Vector3 site = play.FlatSpot(_game.Start, 40f, span: 20f);
        Playthrough.Clearing(_game.Zone, site, 40f);
        _game.Survivor.PlaceOutside((site + new Vector3(12f, 0.3f, 8f)).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        Claim theirs = Claim.Of(Faction.Reavers);
        foreach (string tool in new[] { "drill-t1", "mining-laser-t2", "mining-laser-t3" })
        {
            Vector3 at = site + Vector3.Up * 6f;
            Vessel v = Rig(_game, tool, at, 0f, out string key);
            v.Bar.Picked.Add(key);
            void Hold() { v.Power.ChargeMJ = v.Power.CapacityMJ; v.Bar.Fire(null, _game.Arms, 1f / 60f, true, false); }
            float own = Hp(v.Structure);
            for (int t = 0; t < 240; t++) { Hold(); yield return 0; } // (up to its full turn)
            if (v.Power.Supply < 0.999) throw new InvalidOperationException($"SET-UP MISS: the {tool} gets {v.Power.Supply:P1} of its draw, so its pace says nothing");
            Check(Hp(v.Structure) >= own - 0.01f, $"a {tool} with a clear line harms nothing of its own ship in 4 s ({own - Hp(v.Structure):F1} hit points)");
            var cases = new List<(string Plating, Claim Whose)> { ("iron-plated", theirs), ("combat-plated", theirs), ("iron-plated", Claim.None) };
            if (tool == "drill-t1") cases.AddRange(new[] { ("base-block", theirs), ("hardened-plated", theirs) });
            cases.Add(("iron-plated", Claim.Sleepers));
            foreach (var (plating, whose) in cases)
            {
                Vessel on = v;
                if (whose.Ours) { Raise(v.Structure, plating); v.ApplyEdits(); }
                else
                {
                    var s = new Structure(_game.Zone.Data.Catalogue) { Name = "Tool harm wall" };
                    s.SetCore(new Int3(0, 1, -5), Building.Make(s, s.Catalogue.CoreType), whose);
                    Raise(s, plating);
                    s.DirtyChunks.Clear();
                    on = Vessel.SpawnBase(_game.Zone, s, at.ToNumerics(), 0f);
                }
                Structure w = on.Structure;
                float full = Wall.Sum(c => w.Get(c).Hp), one = w.Get(Wall[0]).Hp;
                bool Gone() => Wall.Any(c => !w.Has(c) || w.Get(c).Broken);
                float rate = Expected(tool, plating), due = rate > 0f ? one / rate : float.PositiveInfinity, took = 0f;
                const float Longest = 4f;
                int ticks = 0;
                var aboard = v.Storage.Contents.Clone();
                for (; ticks < Longest * 60f && !Gone(); ticks++) { Hold(); yield return 0; }
                took = full - Wall.Sum(c => w.Has(c) ? w.Get(c).Hp : 0f);
                int gave = whose.Ours ? v.Storage.Contents.Minus(aboard).Total : 0; // (its own ship's gives nothing)
                string whoseWall = whose.Ours ? "its own ship's" : whose == Claim.None ? "no one's" : "someone else's";
                float s1 = ticks / 60f;
                // (A pulse is 11 ticks; the first can come at once.)
                bool right = due > Longest ? !Gone() && MathF.Abs(took - rate * Longest) <= rate * Longest * 0.12f + 0.05f : Gone() && s1 >= due - 0.3f && s1 <= due * 1.1f + 0.3f;
                Check(right && gave == 0, $"a {tool} on {whoseWall} {plating} wall: {(due > Longest ? $"about {rate:F2} hit points a second, the block standing" : $"a block through in about {due:F1} s")} ({took:F1} off it in {s1:F2} s, {(Gone() ? "a block gone" : "none gone")})");
                if (on != v) _game.Zone.Remove(on);
                foreach (int x in _drive.Wait(3)) { Hold(); yield return x; }
            }
            // A shield in its line, 3 m off: a beam wears it as it would a block; a drill's bit goes in through it.
            foreach (Int3 c in Wall) if (v.Structure.Has(c)) v.Structure.Clear(c);
            v.ApplyEdits();
            Vessel held = Vessel.SpawnBase(_game.Zone, TestRows.Ours(Shielded(_game.Zone.Data.Catalogue)), (at + new Vector3(0f, 0f, -40f)).ToNumerics(), 0f);
            held.Storage.Add("biofuel", 40);
            foreach (int x in _drive.Wait(30)) yield return x;
            held.Power.ChargeMJ = held.Power.CapacityMJ;
            held.Power.ShieldHp = held.Power.ShieldMaxHp; // STAGING: up and whole at once
            foreach (int x in _drive.Wait(2)) yield return x;
            var bubble = held.Power.Bubbles[0];
            N.Vector3 lens = v.ToWorld(new N.Vector3(0.5f, 1.5f, 0f)).ToNumerics();
            held.Body.InParentPosition += lens - new N.Vector3(0f, 0f, bubble.Half.Z + 3f) - Shields.At(held, bubble).Centre;
            held.Binding.Teleport();
            double full1 = bubble.Hp;
            for (int t = 0; t < 240; t++) { Hold(); yield return 0; }
            double lost = full1 - bubble.Hp, want = tool == "drill-t1" ? 0 : Expected(tool, "iron-plated") * 4;
            Check(held.Power.ShieldUp && Math.Abs(lost - want) <= want * 0.12 + 0.05, $"a {tool} on a shield 3 m off for 4 s: {(want > 0 ? $"about {want / 4:F1} hit points a second, as off a block" : "nothing, its bit goes in through it")} ({lost:F1} of {full1:F0} gone)");
            _game.Zone.Remove(held);
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        _game.QueueFree();
        yield return 0;
    }
}
