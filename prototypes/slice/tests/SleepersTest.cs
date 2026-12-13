using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Surface;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Two sleepers on the start world (T2.3 slice 1b): each is a target, hurt and credited as themselves. Sleeper A (the local one)
/// is put on open ground well off a gang's works (forced near the start), and the harness wakes sleeper B 5 m from them
/// (<see cref="Harness.AddSleeper"/>). Then: a hunter set down beside each, set on by that one, bites that one; an NPC's rounds
/// fired at B from beside B's far side hurt B and not A (A stands on past B along the line); B's kill (a creature set down in front
/// of them, shot with a line rifle) is B's experience and not A's; the local visor's XP line shows A's kill and nothing of B's;
/// and in the gang's works a person nearer B fights B while one nearer A fights A. Creatures and the NPC shooter are set down
/// directly, so airless kinds count; both sleepers' health is kept up, so nobody dies. A world whose forced works don't seat is
/// rolled again (another of its kind), three times at most.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/SleepersTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class SleepersTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    Game.Game _game;
    Driver _drive;
    Sleeper _b;
    SurfaceZone Z => _game.Zone;
    WildlifePatch W => Z.Wildlife;
    Sleeper A => _game.Local;

    /// <summary>The way from A to B, flat: B stands 5 m along it.</summary>
    static readonly Vector3 Side = Vector3.Right;

    protected override IEnumerable<int> Scenario()
    {
        var wanted = new Wanted("gang's works seated (forced)", tries: 3);
        foreach (WorldChoice world in World.Rerolls())
        {
            if (!wanted.Again) yield break;
            _game = new Game.Game { Interactive = false, SkipIntro = true, World = world with { Places = new[] { new PlanetSurface.Skies.PlaceWant("sewage_works") { State = PoiState.Abandoned, Occupancy = new OccupancyRoll(Occupant.Gang) } } } };
            AddChild(_game);
            _drive = new Driver(_game);
            foreach (int x in _drive.UntilPlaying()) yield return x;
            PoiSite works = Z.Planet.Pois.FirstOrDefault(s => s.Family.Id == "sewage_works" && s.Instance?.Occupancy?.Main == Occupant.Gang);
            if (works?.Instance.Townsfolk == null) wanted.Lacked(world.ToString());
            else
            {
                wanted.Have();
                foreach (int x in Cases(works)) yield return x;
            }
            _game.QueueFree();
            yield return 0;
        }
    }

    /// <summary>Both sleepers' health and air kept up: the checks hurt them, never kill them.</summary>
    void TopUp()
    {
        foreach (Sleeper s in _game.Sleepers)
        {
            s.Suit.Vitals.Health = s.Suit.Sim.Data.Vitals.Health.Max;
            s.Suit.Vitals.Oxygen = s.Suit.Sim.OxygenCapacity;
        }
    }

    Vector3 Ground(Vector3 p) => Z.Grounds.NaturalAt(p.X, p.Z);

    /// <summary>
    /// Every sleeper is drawn (T7.2; designer, 13 Dec: teammates were invisible capsules): from each one's eyes, looking at the other,
    /// the other's figure is drawn, its body and head in the view and on layers that view draws.
    /// </summary>
    IEnumerable<int> Seen()
    {
        foreach ((Sleeper from, Sleeper to) in new[] { (A, _b), (_b, A) })
        {
            Vector3 eye = from.Body.Eye().Origin, at = to.Body.Eye().Origin;
            _game.FixedCamera = from == A ? null : new Transform3D(Basis.Identity, eye).LookingAt(at, Vector3.Up); // (only A's own eyes are a camera here)
            if (from == A) foreach (int x in _drive.LookAt(at - Vector3.Up * 0.6f)) yield return x;
            for (int i = 0; i < 5; i++) yield return 0;
            Camera3D cam = _game.Camera;
            Node3D figure = _game.FigureOf(to);
            var drawn = figure == null ? new List<MeshInstance3D>() : figure.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToList();
            int shown = drawn.Count(m => (m.Layers & cam.CullMask) != 0 && m.IsVisibleInTree() && cam.IsPositionInFrustum(m.GlobalTransform * m.GetAabb().GetCenter()));
            Check(drawn.Count > 0 && shown == drawn.Count, $"sleeper {from.Id} sees sleeper {to.Id}'s figure: {shown} of {drawn.Count} pieces drawn in its view");
        }
        _game.FixedCamera = null;
    }

    Creature Set(Species s, Vector3 at) => W.Sim.Spawn(s, W.PatchLocal(Ground(at)));

    IEnumerable<int> Cases(PoiSite works)
    {
        Quiet(_game);
        // Open, flat ground well off the gang's works (they would join in), for both sleepers.
        var play = new Playthrough(_game);
        Vector3 worksAt = Z.Planet.NearestCopy(new Vector3(works.Origin.X, 0f, works.Origin.Z), _game.Start), here = _game.Start;
        for (int k = 0; k < 8; k++)
        {
            here = play.FlatSpot(_game.Start, 150f + 60f * k, k * 0.8f, span: 16f);
            if (WildSim.Flat(here - worksAt).Length() > 220f && !W.Sim.InBaseZone(W.PatchLocal(here), 25f)) break;
        }
        foreach (int x in StandAt(_game, here)) yield return x;
        foreach (int x in WildlifeHere(_game)) yield return x;
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), A.Body.WorldFeet + Side * 5f, s => _b = s)) yield return x;
        for (int i = 0; i < 30; i++) { TopUp(); yield return 0; }
        GD.Print($"  (set-up: sleeper A on open ground at {A.Body.WorldFeet}, {WildSim.Flat(A.Body.WorldFeet - worksAt).Length():F0} m off the gang's works; B {A.Body.WorldFeet.DistanceTo(_b.Body.WorldFeet):F1} m from A)");

        foreach (int x in Seen()) yield return x;

        var hurt = new Dictionary<Sleeper, int> { [A] = 0, [_b] = 0 };
        foreach (Sleeper s in _game.Sleepers) s.Hurts += h => { if (h.From != null) hurt[s]++; };

        PlanetFauna fauna = CreatureShotTest.FaunaOf(_game);
        for (ulong k = 1; k <= 8 && (Hunter(fauna) == null || !Walkers(fauna).Any()); k++) fauna = new FaunaGenerator(Z.Data.Wildlife.Fauna).Generate(Z.Planet.Spec.Seed ^ (k * 0x9E3779B97F4A7C15UL), 0.25f, bloom: false);
        Species hunter = Hunter(fauna), small = Walkers(fauna).OrderBy(s => s.Body.Size).FirstOrDefault();
        if (hunter == null || small == null) { Fail("no walking hunter and walker in this world's fauna or 8 others rolled"); yield break; }

        foreach (int x in Bites(hunter, hurt)) yield return x;
        foreach (int x in Round(small)) yield return x;
        foreach (int x in Kills(small)) yield return x;
        foreach (int x in Gang(works)) yield return x;
    }

    static Species Hunter(PlanetFauna f) => f.Species.Where(s => !s.Flies && s.Rig == RigKind.Legged && s.Attack != null && !s.Husk && s.Domestic == DomesticKind.None
        && s.Behaviour is Behaviour.Predator or Behaviour.PackHunter).OrderBy(s => MathF.Abs(s.Body.Size - 1.2f)).FirstOrDefault();

    static IEnumerable<Species> Walkers(PlanetFauna f) => f.Species.Where(s => !s.Flies && s.Rig == RigKind.Legged && !s.Husk);

    /// <summary>A hunter set down 7 m off each sleeper's outer side, each set on by its own sleeper, let loose till both have bitten.</summary>
    IEnumerable<int> Bites(Species hunter, Dictionary<Sleeper, int> hurt)
    {
        Creature ca = Set(hunter, A.Body.WorldFeet - Side * 7f), cb = Set(hunter, _b.Body.WorldFeet + Side * 7f);
        (ca.ProvokedBy, cb.ProvokedBy, ca.ProvokedAt, cb.ProvokedAt) = (A.Target, _b.Target, W.Sim.Time, W.Sim.Time);
        GD.Print($"  (set-up: a {hunter.CommonName} set down 7 m off each sleeper, each set on by its own; the creatures let loose)");
        var bit = new HashSet<(Creature, Sleeper)>();
        void Bit(AttackEvent e) { if (e.Hit) bit.Add((e.Creature, SleeperTarget.Of(e.Target))); }
        W.Attacked += Bit;
        int wasA = hurt[A], wasB = hurt[_b];
        W.Frozen = false;
        for (int i = 0; i < 60 * 30 && !(bit.Contains((ca, A)) && bit.Contains((cb, _b))); i++) { TopUp(); yield return 0; }
        W.Frozen = true;
        W.Attacked -= Bit;
        Check(bit.Contains((ca, A)) && bit.Contains((cb, _b)) && hurt[A] > wasA && hurt[_b] > wasB,
            $"a creature beside each sleeper bites that sleeper: A's by A's {(bit.Contains((ca, A)) ? "yes" : "no")}, B's by B's {(bit.Contains((cb, _b)) ? "yes" : "no")} (bites landed: {string.Join(", ", bit.Select(b => $"{(b.Item1 == ca ? "A's" : b.Item1 == cb ? "B's" : "another")} on {(b.Item2 == A ? "A" : b.Item2 == _b ? "B" : "nobody")}"))}); harm taken A {hurt[A] - wasA}, B {hurt[_b] - wasB}");
        W.Sim.Remove(ca);
        W.Sim.Remove(cb);
    }

    /// <summary>A creature set down 9 m off B's far side fires three line-rifle rounds at B's chest: A stands on past B along their line.</summary>
    IEnumerable<int> Round(Species small)
    {
        Vector3 from = _b.Body.WorldFeet + Side * 9f;
        Creature shooter = Set(small, from);
        WeaponDef rifle = _game.Arms.Table.Get("line-rifle");
        var dealt = new List<object>();
        void Dealt(HitKind k, object thing, float amount) { if (k == HitKind.Player) dealt.Add(thing); }
        _game.Arms.Dealt += Dealt;
        Vector3 muzzle = Ground(from) + Vector3.Up * 1.6f, aim = _b.Body.WorldFeet + _b.Body.WorldUp() * 1.2f;
        GD.Print($"  (set-up: a {small.CommonName} set down 9 m off B's far side fires three {rifle.Name} rounds at B's chest)");
        for (int i = 0; i < 3; i++) _game.Arms.FireFrom(rifle, muzzle, aim - muzzle, 0f, shooter, meant: _b);
        for (int i = 0; i < 90; i++) { TopUp(); yield return 0; }
        _game.Arms.Dealt -= Dealt;
        Check(dealt.Contains(_b) && !dealt.Contains(A), $"an NPC's round fired at sleeper B hurts B, not A ({dealt.Count(d => d == _b)} on B, {dealt.Count(d => d == A)} on A; struck last: {_game.Arms.Recent()})");
        W.Sim.Remove(shooter);
    }

    /// <summary>B shoots a creature set down in front of them till it dies, then A does: whose experience each kill is, and what the local visor's XP line shows.</summary>
    IEnumerable<int> Kills(Species prey)
    {
        var earnedA = new List<string>();
        var earnedB = new List<string>();
        A.Progress.Earned += (_, why) => earnedA.Add(why);
        _b.Progress.Earned += (_, why) => earnedB.Add(why);
        static bool Kill(string why) => why.EndsWith("brought down", StringComparison.Ordinal);
        bool killed = false;
        foreach (int x in Shoot(_b, Side, prey, dead => killed = dead)) yield return x;
        Check(killed && earnedB.Any(Kill) && !earnedA.Any(Kill), $"B's kill raises B's XP, not A's (the {prey.CommonName} {(killed ? "dead" : "never killed")}; B earned: {string.Join(", ", earnedB)}; A earned: {string.Join(", ", earnedA)})");
        List<string> afterB = _game.Visor.XpLines.ToList();
        foreach (int x in Shoot(A, -Side, prey, dead => killed = dead)) yield return x;
        List<string> afterA = _game.Visor.XpLines.ToList();
        Check(killed && !afterB.Any(Kill) && afterA.Any(l => l.StartsWith("+", StringComparison.Ordinal) && l.Contains(" XP ") && Kill(l)),
            $"the local visor shows +N XP for A's earning, nothing for B's (after B's kill: [{string.Join(" | ", afterB)}]; after A's: [{string.Join(" | ", afterA)}])");
    }

    /// <summary>A creature set down 5 m out from a sleeper, held still; the sleeper turned onto it and firing a line rifle round every few ticks till it dies (10 s at most).</summary>
    IEnumerable<int> Shoot(Sleeper by, Vector3 way, Species s, Action<bool> dead)
    {
        Creature c = Set(s, by.Body.WorldFeet + way * 5f);
        for (int i = 0; i < 180 && !(c.Rig is { HitCount: > 0 } r && r.BoundsCenter.DistanceTo(c.Position) < r.BoundsRadius + 1f); i++) yield return 0;
        WeaponDef rifle = _game.Arms.Table.Get("line-rifle");
        for (int t = 0; t < 600 && !c.Dead; t++)
        {
            TopUp();
            Vector3 mid = c.Rig != null ? W.FromPatch(c.Rig.BoundsCenter) : W.FromPatch(c.Position) + Vector3.Up * 0.5f;
            Vector3 to = mid - by.Body.WorldEye();
            by.Body.Yaw = MathF.Atan2(-to.X, -to.Z);
            by.Body.Pitch = MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
            if (t % 8 == 4) _game.Arms.Fire(by, rifle, 1);
            yield return 0;
        }
        dead(c.Dead);
        if (!c.Dead) W.Sim.Remove(c);
    }

    /// <summary>In the gang's works: two of its people well apart, sleeper A put beside one and B beside the other; whom each fights.</summary>
    IEnumerable<int> Gang(PoiSite works)
    {
        Vector3 Cell(PoiGenerator.Gen.Int3 c) => Z.Planet.NearestCopy(new Vector3(works.Origin.X + c.X + 0.5f, works.Origin.Y + c.Y, works.Origin.Z + c.Z + 0.5f), A.Body.WorldFeet);
        Vector3 camp = Cell(works.Instance.Townsfolk.Spots.First().Cell) + Vector3.Up * 0.2f;
        A.Body.PlaceOutside(camp.ToNumerics());
        _b.Body.PlaceOutside((camp + Side).ToNumerics());
        for (int i = 0; i < 3600 && _game.Zone.Places.PlaceOf(works) is not { Ready: true }; i++) { TopUp(); yield return 0; } // (a minute: a busy machine builds it slower)
        Town town = _game.Zone.Places.PlaceOf(works)?.Memory.Town;
        for (int i = 0; i < 600 && town != null && town.People.Any(p => p.Looks == null || p.View == null); i++) { TopUp(); yield return 0; }
        var people = town?.People.Where(p => !p.Dead && !p.Gone && p.Run == null).ToList() ?? new List<Town.Person>();
        var pair = people.SelectMany(p => people.Select(q => (P: p, Q: q))).Where(x => x.P != x.Q).OrderByDescending(x => (x.P.Pos - x.Q.Pos).Length()).FirstOrDefault();
        if (pair.P == null || (pair.P.Pos - pair.Q.Pos).Length() < 6f)
        {
            Fail($"two of the gang 6 m apart in its works ({people.Count} about{(pair.P != null ? $", the farthest pair {(pair.P.Pos - pair.Q.Pos).Length():F1} m apart" : "")})");
            yield break;
        }
        var (p1, p2) = pair;
        Vector3 out1 = (p1.Pos - p2.Pos) with { Y = 0f }, out2 = -out1;
        A.Body.PlaceOutside(town.World(p1.Pos + out1.Normalized() * 1.2f + Vector3.Up * 0.1f).ToNumerics());
        _b.Body.PlaceOutside(town.World(p2.Pos + out2.Normalized() * 1.2f + Vector3.Up * 0.1f).ToNumerics());
        GD.Print($"  (set-up: A put 1.2 m from one of the gang, B 1.2 m from another {(p1.Pos - p2.Pos).Length():F1} m from the first; the works {town.Memory.Mood})");
        for (int i = 0; i < 5; i++) { TopUp(); yield return 0; }
        Sleeper f1 = town.FoeOf(p1), f2 = town.FoeOf(p2);
        string Who(Sleeper s) => s == A ? "A" : s == _b ? "B" : "nobody";
        Check(f1 == A && f2 == _b, $"a town person nearer B targets B while one nearer A targets A (the one by A fights {Who(f1)}, the one by B fights {Who(f2)}; A {(town.World(p1.Pos) - A.Body.WorldFeet).Length():F1} m from the first, B {(town.World(p2.Pos) - _b.Body.WorldFeet).Length():F1} m from the second)");
    }
}
