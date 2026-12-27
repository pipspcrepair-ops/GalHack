using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Each ship weapon's own rhythm of fire and its inaccuracy (F58, 7g; the owner approved the table on 21 Dec): every fixed gun and turret
/// in a line on one powered deck of the player's, each held on a point high ahead, the shots' times logged against its row (a stream, bursts
/// with a pause between, single shots, or the plasma's bolt seen building first), and each round's angle off its aim against the row's
/// spread. A player's Gatling and minigun turret held on a person 300 m off miss by their spread (owner: a ship weapon must not kill a
/// person at range with perfect precision). Run alone with --rhythm.
/// </summary>
public partial class TurretTest
{
    /// <summary>The table's rows, by their blocks: the fixed guns, then the turrets.</summary>
    static readonly string[] Rhythmic = { "gun-gatling", "gun-rocket", "gun-cannon", "gun-laser", "turret-minigun", "turret-rocket", "turret-flak", "turret-pd", "turret-plasma", "turret-artillery" };

    /// <summary>Seconds every gun's trigger is held at most.</summary>
    const float RhythmHeld = 22f;

    /// <summary>A person's half-width, metres: a round passing nearer than this at the range would strike them.</summary>
    const float PersonHalf = 0.4f, PersonRange = 300f;

    /// <summary>How the guns are held: a point ahead and up, this far ahead for this far up.</summary>
    const float Level = 0.9f, Rise = 0.42f;

    static string Pattern(WeaponDef d) =>
        d.Lead > 0f ? $"each bolt built {d.Lead:F2} s first, {d.SecondsPerShot:F2} s apart"
        : d.Pause > 0f ? $"bursts of {d.Burst}, {d.SecondsPerShot:F3} s inside, {d.Pause:F2} s pause"
        : d.SecondsPerShot < 0.5f ? $"a stream {d.SecondsPerShot:F3} s apart" : $"single shots {d.SecondsPerShot:F2} s apart";

    IEnumerable<int> Rhythm(Playthrough play)
    {
        SurfaceZone zone = _game.Zone;
        Catalogue cat = zone.Data.Catalogue;
        var rows = Rhythmic.Select(id => (Type: cat.Type(id), Def: zone.Data.Mounts.OfItem(id))).ToList();
        // Two lines of five, so the deck stands on as little flat ground as it can: the fixed guns, then the turrets.
        // The back line fires over the front one, held on a point Rise up from ahead: the lines stand far enough apart that its widest
        // round, the most its spread throws it low, still clears the front guns' tops (crystal 1645866393680613774: 5 m apart, the
        // artillery's 4 degrees took its first shell into the gun before it, and the burst took the artillery).
        int half = (rows.Count + 1) / 2;
        float lowest = MathF.Atan2(Rise, Level) - Mathf.DegToRad(rows.Skip(half).Max(r => r.Def.Spread));
        int deep = rows.Max(r => r.Type.Size.Z) + 2 + (int)MathF.Ceiling(rows.Take(half).Max(r => r.Type.Size.Y) / MathF.Tan(lowest));
        int length = Math.Max(14, Enumerable.Range(0, 2).Max(k => rows.Skip(k * half).Take(half).Sum(r => r.Type.Size.X + 2) + 2)), width = 2 * deep + 2;
        var s = new Structure(cat) { Name = "Gun line", Mode = GalHack.Structures.CoreMode.Base };
        Block Make(string id) => Building.Make(s, cat.Type(id));
        for (int x = 0; x < length; x++)
            for (int z = 0; z < width; z++) s.Set(new Int3(x, 0, z), Make("iron-plated"));
        var guns = new List<Int3>();
        int cx = 2;
        for (int i = 0; i < rows.Count; i++)
        {
            if (i == half) cx = 2;
            BlockType type = rows[i].Type;
            var p = new Int3(cx, 1, 1 + deep * (i / half));
            if (Building.Place(s, p, Building.Make(s, type), Claim.None) != PlaceError.None) throw new InvalidOperationException($"setup: no room for the {type.Name} at {p}");
            guns.Add(p);
            cx += type.Size.X + 2;
        }
        s.SetCore(new Int3(0, 1, width - 1), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(new Int3(2, 1, width - 1), Make("generator-t1"));
        s.Set(new Int3(4, 1, width - 1), Make("container-t1"));
        CoreCraft.Bank(s, cat, new[] { new Int3(6, 1, width - 1), new Int3(8, 1, width - 1), new Int3(10, 1, width - 1), new Int3(12, 1, width - 1) });
        s.DirtyChunks.Clear();

        float span = Math.Max(length, width) + 6f;
        Vector3 site = play.FlatSpot(_game.Start, 40f, span: span);
        float heading = BarTest.Clearest(_game, site, span);
        Vector3 ahead = BarTest.Ahead(heading);
        Vector3 Ground(Vector3 at) => at with { Y = zone.Grounds.Natural(at.X, at.Z) };
        foreach (int x in Playthrough.ClearPad(zone, site, s)) yield return x; // (a tree or boulder 5 m before the muzzle took the first rocket, and its burst the turret)
        _game.Survivor.PlaceOutside((Ground(site - ahead * (length * 0.5f + 12f)) + Vector3.Up * 0.2f).ToNumerics());
        Vessel v = Vessel.SpawnBase(zone, TestRows.Ours(s), (Ground(site) + Vector3.Up * 0.5f).ToNumerics(), heading);
        foreach (var (ammo, n) in new[] { ("biofuel", 20), ("belt-12mm", 20), ("rocket", 30), ("shells-40mm", 80), ("plasma-charge", 10), ("artillery-shell", 10) }) v.Storage.Add(ammo, n);
        foreach (int x in _drive.Wait(30)) yield return x;

        // Each gun held on a point 300 m off, ahead and up, clear of the ground and of its neighbours.
        float cell = v.Structure.Grid.CellSize;
        Vector3[] onto = guns.Select(p => v.ToWorld(new N.Vector3(p.X + 0.5f, p.Y + 0.5f, p.Z + 0.5f) * cell) + (ahead * Level + Vector3.Up * Rise).Normalized() * PersonRange).ToArray();
        // Each gun's rounds wanted: a magazine's worth, at most 60, in whole bursts, before its trigger is let go.
        int[] wanted = rows.Select(r => Math.Min(r.Def.Magazine, 60) / Math.Max(1, r.Def.Pause > 0f ? r.Def.Burst : 1) * Math.Max(1, r.Def.Pause > 0f ? r.Def.Burst : 1)).ToArray();
        var times = rows.Select(_ => new List<int>()).ToArray();
        var angles = rows.Select(_ => new List<float>()).ToArray();
        var builds = new List<int>();
        ShotPool pool = _game.Arms.Pool;
        int seen = pool.Shots.Where(x => x.Live).Select(x => x.Id).DefaultIfEmpty(0).Max();
        int built = _game.Arms.Flashes.Builds, hums = _game.Arms.Sounds.Played[(int)VoiceKind.Stage];
        GD.Print($"(setup, STAGING: the deck's bank topped up every tick, so no shot waits on power: the rhythm is the gun's; {v.Power.CapacityMJ:F0} MJ)");
        for (int t = 0; t < RhythmHeld * 60; t++)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            for (int i = 0; i < guns.Count; i++)
            {
                // The test's trigger is the only one: a turret that took something as its own target would fire as well.
                if (v.Turrets.TargetOf(guns[i]) is { } own) throw new InvalidOperationException($"SET-UP MISS: the {rows[i].Def.Id} took {own} as its own target, so the rhythm would count two triggers");
                if (times[i].Count < wanted[i]) v.Bar.Shoot(guns[i], null, _game.Arms, 1f / 60f, true, t == 0, onto[i]);
            }
            if (_game.Arms.Flashes.Builds > built)
            {
                builds.Add(t);
                built = _game.Arms.Flashes.Builds;
            }
            if (_shots != null && t == 1)
            {
                // The view for the pictures: ahead of the plasma turret and to one side, its muzzle toward the eye.
                Vector3 gun = v.ToWorld(new N.Vector3(guns[^2].X + 0.5f, guns[^2].Y + 1.5f, guns[^2].Z + 0.5f) * cell);
                Vector3 eye = gun + ahead * 7f + ahead.Cross(Vector3.Up).Normalized() * 4.5f + Vector3.Up * 1.0f;
                View(v, eye, gun + ahead * 0.8f);
            }
            if (_shots != null && builds.Count == 1 && t == builds[0] + 26) Shot("plasma-building.png");
            if (_shots != null && t == 60 * 2 + 25) Shot("line-firing.png");
            Vector3 carry = v.Body.InParentVelocity.ToGodot();
            int newest = seen;
            foreach (Shot shot in pool.Shots)
            {
                if (!shot.Live || shot.Id <= seen) continue;
                newest = Math.Max(newest, shot.Id);
                int k = rows.FindIndex(r => r.Def.Id == shot.Def?.Id);
                if (k < 0) continue;
                times[k].Add(t);
                Vector3 at = shot.Pos.ToGodot(), flew = shot.Vel.ToGodot() - carry;
                angles[k].Add(Mathf.RadToDeg(flew.Normalized().AngleTo((onto[k] - at).Normalized())));
            }
            seen = newest;
            yield return 0;
        }

        // How each gun stands when its trigger is let go: whole and on, and its ammo left in the deck's storage (what stops one short).
        foreach (var (p, i) in guns.Select((p, i) => (p, i)))
            GD.Print($"[rhythm] {rows[i].Def.Id} after: {(v.Structure.TryGet(p, out Block gb) ? $"{(gb.Broken ? "broken" : "whole")}, {(gb.Off ? "off" : "on")}" : "gone")}, {(rows[i].Def.Ammo == "" ? "no ammo" : $"{v.Storage.Count(rows[i].Def.Ammo)} {rows[i].Def.Ammo} left")}, {_game.Arms.Blasts} blasts in all");
        for (int i = 0; i < rows.Count; i++)
        {
            WeaponDef d = rows[i].Def;
            List<int> ts = times[i];
            // The row's gaps, shot to shot: its rpm's inside a burst (or a stream's), its pause after a burst's last round.
            float worst = 0f;
            for (int k = 0; k + 1 < ts.Count; k++)
            {
                float want = d.Pause > 0f && (k + 1) % d.Burst == 0 ? d.Pause : d.SecondsPerShot;
                worst = MathF.Max(worst, MathF.Abs((ts[k + 1] - ts[k]) / 60f - want));
            }
            float first = ts.Count > 0 ? ts[0] / 60f : float.NaN;
            int least = d.Pause > 0f ? 2 * d.Burst : d.SecondsPerShot < 0.5f ? 6 : 3;
            var line = new System.Text.StringBuilder();
            for (int k = 0; k < ts.Count; k++) line.Append(k > 0 && d.Pause > 0f && k % d.Burst == 0 ? " | " : " ").Append((ts[k] / 60f).ToString("F3"));
            GD.Print($"[rhythm] {d.Id}: {ts.Count} shots at{line}");
            Check(ts.Count >= least && worst <= 1.5f / 60f && MathF.Abs(first - d.Lead) <= 1.5f / 60f,
                $"the rhythm of fire of the {d.Name}: {Pattern(d)}; {ts.Count} rounds held, each gap within {worst * 1000f:F0} ms of its row's, the first at {first:F3} s (wanted {d.Lead:F2})");

            List<float> off = angles[i];
            float most = off.DefaultIfEmpty(float.NaN).Max(), mean = off.DefaultIfEmpty(float.NaN).Average();
            bool filled = off.Count < 18 || mean >= 0.45f * d.Spread && mean <= 0.85f * d.Spread;
            Check(off.Count == ts.Count && most <= d.Spread * 1.0001f + 1e-3f && filled,
                $"the inaccuracy of the {d.Name}, ours: {off.Count} rounds off their aim by {mean:F2}° on average and {most:F2}° at most, against its {d.Spread:F1}°"
                + (off.Count < 18 ? " (too few to judge the average)" : ", its average about two thirds of it as a cone's"));
        }

        // A player's fixed gun and turret held on a person at long range miss by their spread.
        foreach (string id in new[] { "gun-gatling", "turret-minigun" })
        {
            int k = Array.IndexOf(Rhythmic, id);
            float[] miss = angles[k].Select(a => PersonRange * MathF.Tan(Mathf.DegToRad(a))).OrderBy(m => m).ToArray();
            int struck = miss.Count(m => m < PersonHalf);
            float median = miss.Length > 0 ? miss[miss.Length / 2] : 0f;
            Check(miss.Length >= 30 && struck <= miss.Length / 20 && median >= 3f,
                $"a player's {rows[k].Def.Name} held dead on a person {PersonRange:F0} m off misses by its spread: {struck} of {miss.Length} rounds pass within {PersonHalf} m of their middle, the median round {median:F1} m off");
        }

        // The plasma's bolts, each seen building at the muzzle first, its hum rising.
        int pk = Array.IndexOf(Rhythmic, "turret-plasma");
        WeaponDef plasma = rows[pk].Def;
        List<int> bolts = times[pk];
        float lead = bolts.Count == builds.Count ? bolts.Zip(builds, (b, g) => MathF.Abs((b - g) / 60f - plasma.Lead)).DefaultIfEmpty(float.NaN).Max() : float.NaN;
        int hummed = _game.Arms.Sounds.Played[(int)VoiceKind.Stage] - hums;
        Check(bolts.Count >= 3 && builds.Count == bolts.Count && lead <= 1.5f / 60f && _game.Arms.Flashes.BuildMost >= 0.9f && hummed == builds.Count,
            $"the plasma turret's every bolt is seen building at its muzzle first: {builds.Count} glows for {bolts.Count} bolts, each begun {plasma.Lead:F2} s before its bolt (to {lead * 1000f:F0} ms), swelling to {_game.Arms.Flashes.BuildMost:P0}, a rising hum with each ({hummed})");
        zone.Remove(v);
    }
}
