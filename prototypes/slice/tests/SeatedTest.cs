using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using S = GalHack.Structures;
using GalHack.Testing;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The seated body (owner, 12 Nov: the character vanished in a chair). On a fresh random world,
/// every chair in the catalogue goes on a small floor of its own, turned a random way,
/// and the sleeper sits in it. Then: the figure is drawn for the player's own first-person camera
/// with only its head left out, the lap in view and the eye clear of everything drawn; its hips
/// are on the chair's seat and its feet on the chair's floor; the camera is at the chair's eye
/// point; its head is inside the part and under its top, and nothing of it pokes out of the part's
/// cells. Nothing of the chair floats: its parts, detail and console screen all reach the floor
/// through what they touch. From outside (third person) the head is drawn too. The hands stay down: the figure's
/// own arms rest on its lap. Nothing of the sitter passes into any chair or living seat: its triangles against the seat's
/// part boxes, none overlapping (owner: nothing passes through shapes). In a ship's cockpit, helmet on or off, no frame that draws the sitter
/// works out where its arms go (--part=arms: that alone).
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/SeatedTest.tscn
/// </summary>
public partial class SeatedTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>How near is near enough for a point on the body, m.</summary>
    const float Near = 0.03f;

    public override void _Ready()
    {
        // (A side thread's limit, 15 minutes: every body in every seat, the packed pairs and the tally after them, on a loaded machine
        // took over 10. A pose that holds the main thread still ends the run, with the watchdog's line.)
        GalHack.Testing.Backstop.Limit(15);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s, {Checks.Looks} LOOK)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed, {Checks.Looks} LOOK)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        S.Catalogue cat = _game.Zone.Data.Catalogue;
        var chairs = cat.Types.Where(t => t != null && Vessel.IsChair(t)).ToList();
        Check(chairs.Count >= 1, $"chairs in the catalogue (a structure is flown from its command chair; no cockpits, owner 12 Dec): {string.Join(", ", chairs.Select(t => t.Id))}");
        Vector3 site = new Playthrough(_game).FlatSpot(_game.Start, 40f, span: 14f);
        foreach (int x in Cockpit(site)) yield return x;
        if (OS.GetCmdlineUserArgs().Contains("--part=arms")) yield break;
        foreach (int x in AtOnce(cat, chairs)) yield return x;
        var rng = new Random((int)(WorldChoice.Tested.Seed % int.MaxValue)); // (the same people for the same world)
        foreach (S.BlockType chair in chairs)
            for (int style = 0; style < chair.StyleCount; style++)
            {
                site += new Vector3(18f, 0f, 0f);
                foreach (int x in Sit(chair, style, site, rng.Next(4))) yield return x;
            }
        // (A chair in each of its styles: each is a look of its own, one box and one id.)
        chairs = chairs.SelectMany(t => t.Styles ?? new[] { t }).ToList();
        var seats = chairs.Concat(cat.Types.Where(t => t?.Living?.Roles.Contains("seat") == true)).ToList();
        GD.Print("the sitter: the sleeper"); Standing(CharacterModel.Sitter);
        foreach (S.BlockType seat in seats) Check(Bare(cat, seat, rng.Next(4), CharacterModel.Sitter).fits, $"-- {seat.Name}{(seat.StyleCount > 1 ? $" ({seat.StyleName})" : "")}: the sleeper fits it");
        Check(Desk(cat, CharacterModel.Sitter), "-- a seat at a desk: the sleeper fits it");
        // At a desk, the tallest anyone is (owner, 13 Dec, PLANNING: checked against the tallest human the people code can roll), in everyday dress.
        Wildlife.Species tallest = End(Person(rng, Wildlife.Sex.Male), true, 1f);
        GD.Print($"the sitter: {tallest.Id}, {tallest.Figure.Height:F2} m, build {tallest.Figure.Build:F2}, padding {tallest.Figure.Padding:F2}");
        Desk(cat, Sitter.Of(tallest));
        foreach (Wildlife.Species body in Bodies(rng))
        {
            Sitter person = Sitter.Of(body);
            Wildlife.Figure f = body.Figure;
            GD.Print($"the sitter: {body.Id}, a {f.Sex} {f.Role}, {f.Height:F2} m, build {f.Build:F2}, padding {f.Padding:F2}, wearing {string.Join(", ", f.Wear)}");
            Standing(person);
            foreach (S.BlockType seat in seats) Bare(cat, seat, rng.Next(4), person);
            Desk(cat, person);
        }
        Wildlife.Species carrier = Person(rng);
        GD.Print($"the sitter with a pack: {carrier.Id}, {carrier.Figure.Height:F2} m, build {carrier.Figure.Build:F2}, padding {carrier.Figure.Padding:F2}");
        Packed(cat, chairs.Concat(seats.Where(t => t.Id == "seat")).Distinct(), carrier);
        Tally();
    }

    /// <summary>
    /// The sleeper sat down in craft of the game's own, its helmet on and then off: where its arms go among the chair's parts and all that stands round it is
    /// worked out by a worker, never by the frame that draws them (a big wreck's cockpit on dune 377445316564764629, 29 Dec: 378 ms in one frame, helmet off).
    /// </summary>
    IEnumerable<int> Cockpit(Vector3 site)
    {
        int most = 0;
        foreach (string file in new[] { "starter", "dart", "shuttle" })
            foreach (bool helmet in new[] { true, false })
            {
                _game.Survivor.PlaceOutside((site + new Vector3(0f, 1f, -16f)).ToNumerics());
                S.Structure plan = TestRows.Ours(S.Blueprint.Load(System.IO.File.ReadAllText(GameData.Own($"data/blueprints/{file}.gbp")), _game.Zone.Data.Catalogue, out _));
                Vessel v = Vessel.Spawn(_game.Zone, plan, site.ToNumerics() + N.Vector3.UnitY * 3f, 0f, landed: true);
                v.Settle();
                var gear = _game.Suit.Sim.Player.Gear;
                if (gear.HelmetOn != helmet) _game.Suit.Sim.ToggleHelmet();
                foreach (int x in _drive.Wait(60)) yield return x;
                S.Int3 at = v.Structure.Devices().Select(d => d.Item1).First(a => Vessel.IsChair(v.Structure.TypeOf(v.Structure.Get(a))));
                S.Block chair = v.Structure.Get(at);
                var clock = Stopwatch.StartNew();
                int own = Vessel.Sitting(v.Structure, chair).Pose.Seat.Length, all = Vessel.Sitting(v.Structure, chair, null, at).Pose.Seat.Length;
                double ms = clock.Elapsed.TotalMilliseconds;
                most = Math.Max(most, all - own);
                int before = Sitter.Searched;
                bool sat = _game.Survivor.Sit(v);
                // (Till the answer drawn is the worker's, for all that stands round the chair, then a while more of it.)
                int t = 0;
                for (; t < 60 * 30 && v.Sitter.Seat?.Length != all; t++) yield return 0;
                foreach (int x in _drive.Wait(90)) yield return x;
                if (!sat || v.Sitter.Seat?.Length != all || gear.HelmetOn != helmet || _game.Survivor.Seated != v)
                    Fail($"SET-UP MISS: the sleeper isn't sitting in the {v.Structure.Name} among its {all} parts, its helmet {(helmet ? "on" : "off")} (sat {sat}, {v.Sitter.Seat?.Length ?? 0} parts after {t / 60f:F1} s, helmet {(gear.HelmetOn ? "on" : "off")})");
                int searched = Sitter.Searched - before;
                Check(searched == 0, $"sat down in the {v.Structure.Name}, helmet {(helmet ? "on" : "off")}, {own} parts of its chair and {all - own} round it ({ms:F0} ms to work out): no frame that draws the sitter works out where its arms go ({searched} worked out by one)");
                _game.Survivor.StandUp();
                foreach (int x in _drive.Wait(5)) yield return x;
                _game.Survivor.PlaceOutside((site + new Vector3(0f, 1f, -16f)).ToNumerics());
                _game.Zone.Remove(v);
                foreach (int x in _drive.Wait(10)) yield return x;
            }
        if (most == 0) Fail("SET-UP MISS: nothing stands round the chair of any of these craft");
    }

    /// <summary>
    /// Many chairs seated at once, as the first structure of a game has its workers do (Vessel.ReadyChairs): each look by a dozen workers
    /// together, each with a body of its own, round after round; every answer is the one worked out alone.
    /// </summary>
    static IEnumerable<int> AtOnce(S.Catalogue cat, List<S.BlockType> chairs)
    {
        const int together = 12, rounds = 6;
        S.Structure s = new(cat);
        var blocks = chairs.SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => S.Building.Make(s, t, null, S.Orientations.Identity, k))).ToList();
        (N.Vector3, float, float, float, float, Aabb?, Aabb?, bool, string) Alone(S.Block chair)
        {
            Sitter who = CharacterModel.Sitter.Again();
            var (sit, drop, pose, fits) = Vessel.Sitting(s, chair, who);
            who.Pose(drop, pose);
            return (sit, drop, pose.Rise, pose.Tilt, pose.Swing, pose.Rest0, pose.Rest1, fits, string.Join("; ", who.Triangles(who.ArmPieces).Select(t => t[0].Snapped(0.001f)).Where((_, i) => i % 40 == 0)));
        }
        var want = blocks.Select(Alone).ToList();
        int wrong = 0, threw = 0;
        string first = "";
        for (int r = 0; r < rounds; r++)
        {
            var jobs = Enumerable.Range(0, together).Select(i => System.Threading.Tasks.Task.Run(() =>
            {
                int k = (i + r) % blocks.Count;
                try { if (Alone(blocks[k]) != want[k]) System.Threading.Interlocked.Increment(ref wrong); }
                catch (Exception e) { System.Threading.Interlocked.Increment(ref threw); lock (blocks) first = $": {e.GetType().Name}, {e.Message}"; }
            })).ToArray();
            while (!jobs.All(j => j.IsCompleted)) yield return 0;
        }
        Check(wrong == 0 && threw == 0, $"{blocks.Count} chair looks each seated by {together} workers at once, {rounds} times over: every answer is the one worked out alone ({wrong} differ, {threw} threw{first})");
    }

    /// <summary>
    /// The bodies seated (owner, 13 Dec: "use a regular default human npc model"), short to tall: the smallest and the biggest grown
    /// human the people code can roll (its height, leg, build, shoulder and hip ends, the bulkiest dress), one rolled as it rolls them
    /// but in the bulkiest dress, and four rolled as it rolls them.
    /// </summary>
    internal static List<Wildlife.Species> Bodies(Random rng)
    {
        var list = new List<Wildlife.Species> { End(Person(rng, Wildlife.Sex.Female), false, 1f), End(Person(rng, Wildlife.Sex.Male), true, Bulkiest), Bulky(Person(rng)) };
        for (int i = 0; i < 4; i++) list.Add(Person(rng));
        // Tailed folk (owner, 14 Dec: "Side, then lap, else refuse"): every tail kind, on the smallest body and on the biggest.
        foreach (string kind in Tails)
        {
            list.Add(Tailed(End(Person(rng, Wildlife.Sex.Female), false, 1f), kind, false));
            list.Add(Tailed(End(Person(rng, Wildlife.Sex.Male), true, Bulkiest), kind, true));
        }
        return list;
    }

    /// <summary>The padding from which a body is an extreme the seats may refuse (coordinator, 14 Dec: 1.42 to 1.47).</summary>
    const float Extreme = 1.42f;

    /// <summary>Every tail a folk can have (Peoples.Folk's tail socket).</summary>
    internal static readonly string[] Tails = { "stub", "whip", "tufted", "thick", "bushy", "fan" };

    /// <summary>
    /// A body as a tailed folk: its tail of one kind, its shortest or longest (Peoples.Folk's ranges), and a back feature (spines on
    /// the long, a ridge on the short), checked against the backrests as the rest of the body is.
    /// </summary>
    internal static Wildlife.Species Tailed(Wildlife.Species s, string kind, bool longest)
    {
        Wildlife.Species t = s.Copy();
        t.Figure = s.Figure.Clone();
        var (lo, hi) = kind switch { "stub" => (0.12f, 0.2f), "fan" => (0.3f, 0.45f), "thick" => (0.6f, 0.95f), _ => (0.55f, 0.9f) };
        t.Figure.Folk = new Wildlife.Folk
        {
            Id = $"tailed-{kind}", Human = false, Tail = kind, TailLength = longest ? hi : lo, Back = longest ? "spines" : "ridge",
            Covering = kind switch { "thick" => "scales", "fan" => "feathers", "bushy" or "tufted" => "fur", _ => "skin" },
        };
        t.Id = $"{s.Id}-{kind}-tail";
        return t;
    }

    /// <summary>A body as rolled, in the bulkiest dress (<see cref="Bulkiest"/>).</summary>
    internal static Wildlife.Species Bulky(Wildlife.Species s)
    {
        Wildlife.Species dressed = s.Copy();
        dressed.Figure = s.Figure.Clone();
        dressed.Figure.Padding = Bulkiest;
        dressed.Figure.Measure();
        dressed.Id = s.Id + "-bulkiest";
        return dressed;
    }

    /// <summary>The bulkiest dress the people code puts on anyone: its padding (wildlife.json's most, 1.3, and three layers over it, PeopleGenerator.Layer).</summary>
    internal const float Bulkiest = 1.3f + 0.17f;

    /// <summary>A grown human at the people code's end, the least or the most of everything it rolls (PeopleGenerator.Person, Figure.Measure).</summary>
    internal static Wildlife.Species End(Wildlife.Species s, bool most, float padding)
    {
        var tables = Wildlife.DataFiles.LoadWildlife().People;
        Wildlife.Species e = s.Copy();
        Wildlife.Figure f = e.Figure = s.Figure.Clone();
        float[] h = most ? tables.HeightMale : tables.HeightFemale;
        f.Height = h[0] + (most ? 1.7f : -1.7f) * h[1];
        f.LegK = most ? 1.08f : 0.92f;
        f.Build = most ? 1f : 0f;
        f.ShoulderK = f.HipK = most ? 1.12f : 0.88f;
        f.Padding = padding;
        f.Measure();
        e.Body.Size = e.Body.Height = f.Torso;
        e.Body.Width = f.ShoulderW * 2f;
        e.Body.LegLength = f.LegLength;
        e.Body.HeadSize = f.HeadRadius / 0.6f;
        e.Body.NeckLength = f.Neck;
        e.Id = s.Id + (most ? "-biggest" : "-smallest") + (padding > 1f ? "-bulkiest" : "");
        return e;
    }

    /// <summary>
    /// A desk seat drawn up to a desk, the body in it: nothing of it touches the desk, knees under the apron and thighs under the top
    /// at least 1 cm clear. Whether the body fits the seat (one refused it is judged no further).
    /// </summary>
    static bool Desk(S.Catalogue cat, Sitter who)
    {
        var s = new S.Structure(cat) { Name = "desk" };
        var (da, db) = LivingTest.At(s, cat.Type("desk-1x1x1"), new S.Int3(0, 1, 1), LivingTest.Facing(S.Dir.NegZ));
        s.Set(da, db);
        var (sa, sb) = LivingTest.At(s, cat.Type("seat"), new S.Int3(0, 1, 0), LivingTest.Facing(S.Dir.PosZ));
        s.Set(sa, sb);
        var (place, tris, drop, pose, fits) = Seat(s, sa, sb, who, "a seat at a desk", (da, db));
        if (!fits) return false;
        S.BlockType look = s.LookOf(db);
        var boxes = look.Solids.Select((p, i) => (name: $"desk part {i}", box: PartBox(s, da, db, p))).ToList();
        // Under it, the legs (the forearms may lie on its top).
        var under = who.Triangles(new[] { "leg0u", "leg1u", "leg0l", "leg1l" }).Select(q => q.Select(v => place * v).ToArray()).ToList();
        float seatTop = place.Origin.Y + drop, gap = float.MaxValue;
        string closest = "";
        foreach (var (name, box) in boxes.Where(q => q.box.Position.Y > seatTop))
            foreach (Vector3[] t in under)
                if (Sitter.Clip(t, (0, box.Position.X, 1f), (0, box.End.X, -1f), (2, box.Position.Z, 1f), (2, box.End.Z, -1f)) is { } poly
                    && box.Position.Y - poly.Max(v => v.Y) is float g && g < gap)
                    (gap, closest) = (g, name);
        float knee = who.Triangles(new[] { "leg0u", "leg1u", "leg0l", "leg1l" }).SelectMany(v => v).Max(v => v.Y);
        float hands = who.Triangles(who.Rig.Layout.Pieces.Select(q => q.Name).Where(q => q.StartsWith("hand") || q is "arm0l" or "arm1l").ToArray()).SelectMany(v => v).Max(v => v.Y);
        Check(gap >= Sitter.Gap, $"-- at the desk: its legs {gap * 100f:F1} cm under {closest} at the closest, its knees' top {knee:F3} m and its forearms' and hands' {hands:F3} m over the floor (hips {pose.Rise:F3} m over the seat, thighs down {pose.Tilt * 180f / MathF.PI:F1} degrees)");
        return true;
    }

    /// <summary>
    /// A pack moves the sitter forward (owner, 13 Dec: "Slide people forward on the seat makes sense if they have a backpack on"):
    /// the same body with a pack on and without, in each seat; the packed hips sit forward by what the pack adds behind, and
    /// nothing passes into the seat either way.
    /// </summary>
    static void Packed(S.Catalogue cat, IEnumerable<S.BlockType> seats, Wildlife.Species bare)
    {
        Wildlife.Species packed = bare.Copy();
        packed.Figure = bare.Figure.Clone();
        packed.Figure.Wear.RemoveWhere(w => Wildlife.HumanBody.Slot(w) == "back");
        packed.Figure.Wear.Add("backpack");
        packed.Id = bare.Id + "-packed";
        Wildlife.Species without = bare.Copy();
        without.Figure = bare.Figure.Clone();
        without.Figure.Wear.RemoveWhere(w => Wildlife.HumanBody.Slot(w) == "back");
        without.Id = bare.Id + "-bare";
        Sitter a = Sitter.Of(without), b = Sitter.Of(packed);
        // How much deeper the pack makes the back, at its deepest: band by band up from the seat (a seat's back meets whichever band reaches it first).
        float depth = Enumerable.Range(0, 20).Select(i => b.Behind(-1f, 1f, i * 0.05f, i * 0.05f + 0.05f, 0.1f) - a.Behind(-1f, 1f, i * 0.05f, i * 0.05f + 0.05f, 0.1f))
            .Where(float.IsFinite).DefaultIfEmpty(0f).Max();
        foreach (S.BlockType seat in seats)
        {
            Vector3 x = Bare(cat, seat, 0, a).hips, y = Bare(cat, seat, 0, b).hips;
            float ahead = new Vector2(x.X - y.X, x.Z - y.Z).Length();
            Check(ahead > 0.01f && ahead <= depth + 0.01f, $"-- {seat.Name} ({seat.StyleName}): a pack up to {depth * 100f:F1} cm deep sits the hips {ahead * 100f:F1} cm forward (no further than the pack is deep where the seat's back meets it)");
        }
    }

    /// <summary>The people's own body (owner, 13 Dec: "use a regular default human npc model"): a grown worker of a human folk, rolled as the people code rolls one.</summary>
    internal static Wildlife.Species Person(Random rng, Wildlife.Sex? sex = null)
    {
        var tables = Wildlife.DataFiles.LoadWildlife().People;
        while (true)
        {
            ulong seed = (ulong)rng.NextInt64();
            var s = new Wildlife.PeopleGenerator(tables, new Wildlife.WorldConditions { Seed = seed, Alienness = 0f, TempC = rng.Next(-30, 41) }).Person(seed, Wildlife.PersonRole.Worker);
            if (s.Figure.Folk?.Human != false && s.Figure.Stage == Wildlife.LifeStage.Adult && (sex == null || s.Figure.Sex == sex)) return s;
        }
    }

    /// <summary>
    /// A seat on its own, turned this many quarter turns, a person of the world seated in it by the one rule (<see cref="Vessel.Sitting"/>):
    /// its feet on the floor or hanging clear, and nothing of the body passes into any part of it. In a chair, where its eye is.
    /// </summary>
    static (Vector3 hips, bool fits) Bare(S.Catalogue cat, S.BlockType type, int turns, Sitter who)
    {
        var s = new S.Structure(cat) { Name = type.Id };
        int style = type.Styles == null ? 0 : Array.IndexOf(type.Styles, type);
        var (anchor, block) = LivingTest.At(s, type, Anchor, S.Orientations.Rotate(S.Orientations.Identity, 1, turns), style);
        s.Set(anchor, block);
        var sat = Seat(s, anchor, block, who, $"{type.Name} ({type.StyleName}), turned {turns * 90} degrees");
        return (sat.place * who.At("body"), sat.fits);
    }

    /// <summary>
    /// A body seated by the one rule (<see cref="Vessel.Sitting"/>) in a seat of a structure, checked: its feet on the floor or hanging
    /// clear, and nothing of it passes into any part of the seat or of the blocks <paramref name="near"/> it. In a chair, where its
    /// eye is. Every seated body drawn for a shot is checked by it too (GreySheetTest). The body is left posed, at the place returned.
    /// </summary>
    internal static (Transform3D place, List<Vector3[]> tris, float drop, SitPose pose, bool fits) Seat(S.Structure s, S.Int3 anchor, S.Block block, Sitter who, string what, params (S.Int3 anchor, S.Block block)[] near)
    {
        var (sit, drop, pose, fits) = Vessel.Sitting(s, block, who, anchor);
        Basis turn = VesselRoles.BasisOf(s, anchor);
        float cell = s.Grid.CellSize;
        var place = new Transform3D(turn, (s.PointOf(anchor, block, sit) * cell).ToGodot() - turn.Y * drop);
        who.Pose(drop, pose);
        var tris = who.Triangles().Select(t => t.Select(p => place * p).ToArray()).ToList();
        float sole = who.Triangles(new[] { "leg0f", "leg1f" }).SelectMany(t => t).Min(p => p.Y);
        S.BlockType look = s.LookOf(block);
        Check(sole >= -0.0001f, $"-- {look.Name}: its feet are on the floor {drop:F2} m under the seat, or hang clear of it ({sole * 100f:F1} cm over it)");
        // Hanging feet hang from bent knees, never legs stuck out stiff (PLANNING, 14 Dec: no seated knee straighter than 120 degrees
        // unless the feet are planted).
        float knee = Enumerable.Range(0, 2).Max(k => 180f - Mathf.RadToDeg((who.At($"leg{k}l") - who.At($"leg{k}u")).AngleTo(who.At($"leg{k}f") - who.At($"leg{k}l"))));
        Check(sole < 0.0001f || knee <= 120f, $"-- {look.Name}: its knees bend to {knee:F0} degrees at the straightest, its feet {(sole < 0.0001f ? "planted" : $"hanging {sole * 100f:F1} cm")} (no straighter than 120 unless planted)");
        var boxes = new[] { (anchor, block) }.Concat(near).SelectMany(q => s.LookOf(q.block).Solids.Select((p, i) => (name: $"{s.LookOf(q.block).Id} part {i}", box: PartBox(s, q.anchor, q.block, p)))).ToList();
        string eye = "";
        if (Vessel.IsChair(look))
        {
            Vector3 at = place * who.Eye, hips = place * who.At("body"), head = place * who.At("head");
            eye = $"; the eye {(hips - at).Dot(turn.Z):F3} m ahead of the hips, the head {(head - at).Length():F3} m from it ({(head - at).Dot(turn.Y):F3} up)";
        }
        // (The sleeper fits every seat: checked where it is seated, Scenario.)
        // (Why, among the very boxes the one rule refused it on: Vessel.Sitting's.)
        string why = fits ? null : who.Refusal(pose.Seat);
        // Every grown body sits in the chair, the bench and a seat (at a desk too), whatever it wears (coordinator, 14 Dec: dress
        // rides the bones, so long dress fits as short does), unless its body crowds a part. A tail that clears no way, or an extreme
        // body (padding 1.42 and up) refused for any reason, is accepted (coordinator, 14 Dec): a LOOK line with its reason.
        if (who != CharacterModel.Sitter && look.Id is "command-chair" or "bench" or "seat")
        {
            string line = $"-- {what}: a grown body (padding {who.Rig.Species.Figure.Padding:F2}) fits it or crowds it{(fits ? "" : $" (refused: {why})")}";
            if (!fits && (who.Rig.Species.Figure.Padding >= Extreme || why?.StartsWith("no tail") == true)) Look(false, line);
            else Check(fits || why?.StartsWith("crowds") == true, line);
        }
        var armTris = who.Triangles(who.ArmPieces).Select(t => t.Select(p => place * p).ToArray()).ToList();
        var bodyTris = who.Triangles(who.BodyPieces).Select(t => t.Select(p => place * p).ToArray()).ToList();
        Passes(bodyTris, armTris, boxes, place, fits ? $"-- {what}: nothing of the sitter passes into it or into itself{eye}" : $"-- {what}: the sitter doesn't fit it, so it is refused the seat ({why ?? "nothing refuses it"})", pose, who, fits, why);
        if (!fits)
        {
            Refusals.Add((look.Name, $"padding {who.Rig.Species.Figure.Padding:F2}: {why ?? "no reason"}"));
            return (place, tris, drop, pose, fits); // (a refused body never sits: nothing more of it to judge)
        }
        _sat++;
        var local = boxes.Select(q => place.AffineInverse() * q.box).ToList();
        // It sits on the seat (owner, 14 Dec: "he not even sitting on the seat anymore"): straight under the buttocks' lowest point, the
        // seat's own top (the parts as high as the seat, <paramref name="drop"/> over the floor). The thighs may carry it a little over
        // (their underside rests first, SitOn); more than a centimetre is a look.
        Vector3 bottom = who.Bottom;
        bool on = local.Any(q => bottom.X >= q.Position.X && bottom.X <= q.End.X && bottom.Z >= q.Position.Z && bottom.Z <= q.End.Z && MathF.Abs(q.End.Y - drop) < 0.01f);
        float over = bottom.Y - drop;
        string where = $"the buttocks' lowest point {over * 100f:F1} cm over the seat's top, {(on ? "on" : "with nothing of")} the seat under it";
        Check(on, $"-- {what}: it sits on the seat: {where}");
        if (on) Look(over <= 0.01f, $"-- {what}: its buttocks rest on the seat: {where} (at most 1.0, the thighs carrying it)");
        // A seated body's dress clears its body (a refused body never sits).
        Dressed(who, what);
        Tail(who, what, local);
        Back(who, what, pose);
        // A resting hand never floats (coordinator, 14 Dec): its palm's lowest point within Gap + 1 cm of what it rests on, straight down.
        for (int side = 0; side < 2; side++)
        {
            if (who.Lying(side, pose) is not float lying) continue; // (a hand that hangs rests on nothing: the look below)
            _hands++;
            Check(lying <= Sitter.Gap + 0.01f, $"-- {what}: hand {side} rests {lying * 100f:F1} cm over what it rests on (at most {(Sitter.Gap + 0.01f) * 100f:F1}; {((side == 0 ? pose.Rest0 : pose.Rest1) is Aabb r ? $"a rest, its top {r.End.Y:F3}" : "no rest")}, the elbow {who.At($"arm{side}l").Y:F3} m up)");
        }
        // An everyday body rests both hands, on a rest or its thigh, in the chair and on the bench (coordinator, 14 Dec: no arm
        // hanging over an armrest's front).
        if (who.Rig.Species.Figure.Padding <= 1.30f && look.Id is "command-chair" or "bench")
            Look(new[] { 0, 1 }.All(side => who.Lying(side, pose) != null), $"-- {what}: an everyday body (padding {who.Rig.Species.Figure.Padding:F2}) rests both hands, on a rest or the thigh ({string.Join(", ", new[] { 0, 1 }.Select(side => who.Lying(side, pose) != null ? $"hand {side} rests" : $"hand {side} hangs ({who.ArmWhy(side)})"))})");
        return (place, tris, drop, pose, fits);
    }

    /// <summary>Bodies seated this run, tails judged, back features judged against a backrest, resting hands judged (Tally fails a kind none of).</summary>
    static int _sat, _tails, _backs, _hands;

    /// <summary>
    /// A seated tail clears the seat, the body and its dress (owner, 14 Dec: "Side, then lap, else refuse"); past the seat's edge it
    /// hangs down, never flat in the air (owner, 14 Dec; coordinator, 14 Dec: one check): there, no bone runs within 30 degrees of level
    /// but one lying on the floor, and its end is under the edge by half the length past it, or on the floor. (The edge: the footprint
    /// and top of the parts under the hips. A bone is past it where its end is.) A body with no tail has none to judge (counted: Tally).
    /// </summary>
    static void Tail(Sitter who, string what, List<Aabb> local)
    {
        if (who.TailWay == "none") return;
        _tails++;
        Check(who.TailClears(local), $"-- {what}: its {who.Rig.Species.Figure.Folk?.Tail} tail ({FolkBody(who)}) lies {who.TailWay}, clear of the seat, its body and its dress");
        if (who.TailWay == "carried") return;
        Wildlife.Figure tf = who.Rig.Species.Figure;
        int n = Wildlife.FolkBody.TailBones(tf);
        float seg = Wildlife.FolkBody.TailLength(tf) / n, floor = who.TailDepth + 0.02f;
        var under = local.Where(q => q.End.Y <= who.At("body").Y && q.End.Y > floor).ToList();
        float edge = under.Select(q => q.End.Y).DefaultIfEmpty(0f).Max();
        bool Past(Vector3 v) => !under.Any(q => v.X >= q.Position.X && v.X <= q.End.X && v.Z >= q.Position.Z && v.Z <= q.End.Z);
        var past = Enumerable.Range(0, n).Select(i => who.Rig.Pose[who.Rig.Layout.Pieces.FindIndex(q => q.Name == $"tail{i}")]).Select(t => (From: t.Origin, To: t * (Vector3.Up * seg))).Where(b => Past(b.To)).ToList();
        float steep = past.Where(b => MathF.Max(b.From.Y, b.To.Y) > floor).Select(b => Mathf.RadToDeg(MathF.Asin(Math.Clamp(MathF.Abs(b.To.Y - b.From.Y) / b.From.DistanceTo(b.To), 0f, 1f)))).DefaultIfEmpty(90f).Min();
        float length = past.Sum(b => b.From.DistanceTo(b.To)), end = past.Count > 0 ? past[^1].To.Y : edge;
        Look(steep >= 30f && (end <= edge - length / 2f || end <= floor),
            $"-- {what}: past the seat's edge its tail hangs ({who.TailWay}): {past.Count} bones past it, the least steep off the floor {steep:F0} degrees (at least 30), its end {(edge - end) * 100f:F1} cm under the edge (at least {length * 50f:F1}) or on the floor ({end * 100f:F1} cm up)");
    }

    /// <summary>
    /// A folk's back feature (spines, a ridge) against the backrest: how near it comes (coordinator, 14 Dec: a figure for it). A body with
    /// no back feature, or a seat with no backrest behind it, has none to judge (counted: Tally).
    /// </summary>
    static void Back(Sitter who, string what, SitPose pose)
    {
        if (who.Rig.Species.Figure.Folk?.Back is not { Length: > 0 } feature) return;
        float hip = who.At("leg0u").Y, behind = who.At("body").Z;
        var back = who.Triangles(new[] { "body" }).SelectMany(t => t).ToList();
        var rests = pose.Seat.Where(b => b.End.Y > hip + 0.1f && b.Position.Z > behind)
            .Select(b => b.Position.Z - back.Where(v => v.X >= b.Position.X && v.X <= b.End.X && v.Y >= b.Position.Y && v.Y <= b.End.Y).Select(v => v.Z).DefaultIfEmpty(float.NegativeInfinity).Max()).ToList();
        if (rests.Count == 0) return;
        _backs++;
        Check(rests.Min() >= Sitter.Gap - 1e-4f, $"-- {what}: its back's {feature} stand {rests.Min() * 100f:F1} cm off the backrest");
    }

    /// <summary>A tail's length and root radius, cm, for the log.</summary>
    static string FolkBody(Sitter who) => $"{Wildlife.FolkBody.TailLength(who.Rig.Species.Figure) * 100f:F0} cm long, {Wildlife.FolkBody.TailRoot(who.Rig.Species.Figure) * 100f:F1} cm root, {who.TailRadius * 100f:F1} cm out, {who.TailDepth * 100f:F1} cm deep";

    /// <summary>Every refusal this run, by seat: the body's padding and why (<see cref="Sitter.Refusal"/>).</summary>
    internal static readonly List<(string Seat, string Body)> Refusals = new();

    /// <summary>The refusals, counted per seat.</summary>
    internal static void Tally()
    {
        foreach (var seat in Refusals.GroupBy(r => r.Seat))
            GD.Print($"refused -- {seat.Key}: {seat.Count()}: {string.Join("; ", seat.Select(r => r.Body))}");
        if (Refusals.Count == 0) GD.Print("refused -- none");
        // Every per-body judgement came up this run (Bodies rolls every tail kind with a back feature; the chair has a backrest).
        Check(_sat > 0 && _hands > 0, $"bodies sat this run, their resting hands judged ({_sat} seated, {_hands} hands resting)");
        Check(_tails > 0, $"tailed bodies sat this run, each tail judged clear of the seat, its body and its dress ({_tails})");
        Check(_backs > 0, $"a back feature was judged against a backrest this run ({_backs})");
    }

    /// <summary>One face of a part of a block, as a box in its structure's frame, m.</summary>
    static Aabb FaceBox(S.Structure s, S.Int3 anchor, S.Block block, S.Polygon face) =>
        BoxOf(face.Points.Select(p => (s.PointOf(anchor, block, p) * s.Grid.CellSize).ToGodot()));

    /// <summary>A part's box, structure-local metres (the tightest box a part has: its own bounds).</summary>
    internal static Aabb PartBox(S.Structure s, S.Int3 anchor, S.Block block, S.Part p) => BoxOf(Enumerable.Range(0, 8)
        .Select(c => s.PointOf(anchor, block, new System.Numerics.Vector3((c & 1) == 0 ? p.Min.X : p.Max.X, (c & 2) == 0 ? p.Min.Y : p.Max.Y, (c & 4) == 0 ? p.Min.Z : p.Max.Z)).ToGodot() * s.Grid.CellSize));

    /// <summary>
    /// Nothing passes through shapes (owner): not one of the body's triangles passes into any of the seat's part boxes, by
    /// separating axes; touching is not passing in, so the overlap allowed is none. A refused body is one the rule itself
    /// refuses, saying why (<see cref="Sitter.Refusal"/>: it crowds the seat, or no arm pose clears).
    /// </summary>
    static void Passes(List<Vector3[]> tris, List<Vector3[]> armTris, List<(string name, Aabb box)> boxes, Transform3D place, string what, SitPose pose, Sitter who, bool fits = true, string why = null)
    {
        string By(Aabb box) => who.BodyPieces.FirstOrDefault(n => who.Triangles(new[] { n }).Any(t => Sitter.Into(t.Select(v => place * v).ToArray(), box))) ?? "?";
        var into = boxes.Where(q => tris.Any(t => Sitter.Into(t, q.box))).Select(q => (q.name, by: By(q.box))).ToList();
        string Local(Aabb b) => (place.AffineInverse() * b) is var l ? $" ({l.Position.X:F2}..{l.End.X:F2}, {l.Position.Y:F2}..{l.End.Y:F2}, {l.Position.Z:F2}..{l.End.Z:F2} in its frame)" : "";
        var arms = boxes.Where(q => armTris.Any(t => Sitter.Into(t, q.box))).Select(q => q.name + Local(q.box))
            .Concat(new[] { 0, 1 }.SelectMany(side => who.Touching(side).Select(h => $"its own {h.Piece} by its {h.By} (at {h.At.X:F2}, {h.At.Y:F2}, {h.At.Z:F2} in the {h.Piece}, {h.FromJoint * 100f:F1} cm from the shoulder, its sphere {who.Shoulder(side) * 100f:F1} cm)"))).ToList();
        string Way(Aabb? rest) => rest != null ? "forearm on the rest" : "hand in the lap";
        // Why a refused body is refused: what of it crowds which part (Sitter.Crowding, the rule itself), into it or nearer than Gap.
        var crowd = fits ? new() : who.Crowding(boxes.Select(q => place.AffineInverse() * q.box).ToList())
            .Select(c => $"{boxes[c.Box].name} by its {c.Piece}{(into.Any(q => q.name == boxes[c.Box].name) ? "" : $" (nearer than {Sitter.Gap * 1000f:F0} mm)")}").ToList();
        Check(fits ? into.Count == 0 && arms.Count == 0 : why != null,
            $"{what}, arms: {Way(pose.Rest0)}, {Way(pose.Rest1)}: {tris.Count + armTris.Count} triangles against {boxes.Count} boxes, hips {pose.Rise:F3} m over the seat, thighs down {pose.Tilt * 180f / MathF.PI:F1} degrees{(pose.Swing > 0f ? $", shins swung {pose.Swing * 180f / MathF.PI:F1} degrees forward" : "")}{(fits && into.Count > 0 ? "; into " + string.Join(", ", into.Select(q => $"{q.name} by its {q.by}")) : "")}{(crowd.Count > 0 ? "; crowds " + string.Join(", ", crowd) : "")}{(fits && arms.Count > 0 ? "; FAULT, an arm doesn't clear: into " + string.Join(", ", arms) : "")}");
    }

    /// <summary>
    /// Standing, arms down: where the people's own standing pose lays an arm into its torso or legs outside the shoulder's joint
    /// (<see cref="Sitter.Touching"/>), that is said as a finding (the people's standing pose, not the seated arms; not this test's to fail).
    /// </summary>
    static void Standing(Sitter who)
    {
        who.Rig.Drive(new Wildlife.Gesture());
        var hits = new[] { 0, 1 }.SelectMany(side => who.Touching(side)).ToList();
        GD.Print($"  standing, its shoulder joints' spheres {who.Shoulder(0) * 100f:F1} and {who.Shoulder(1) * 100f:F1} cm");
        if (hits.Count > 0) GD.Print($"  finding: standing, the people's pose itself lays {string.Join(", ", hits.Select(x => $"its {x.By} into its {x.Piece} (at {x.At.X:F2}, {x.At.Y:F2}, {x.At.Z:F2}, {x.FromJoint * 100f:F1} cm from the shoulder)"))}");
        Dressed(who, "standing");
        // Walking: two strides walked on the spot, every third frame of the second one, the stride's extremes among them.
        var walk = new Wildlife.Gesture { Speed = Pace };
        float widest = 0f;
        (string, string, Vector3, float, float)? hit = null;
        string frame = "";
        for (int k = 0; k <= 120 && hit == null; k++)
        {
            walk.Clock = _walkClock += 1f / 60f;
            walk.Walked = Pace * walk.Clock;
            who.Rig.Drive(walk);
            if (k < 60 || k % 3 != 0) continue;
            widest = MathF.Max(widest, Mathf.RadToDeg((who.At("leg0l") - who.At("leg0u")).AngleTo(who.At("leg1l") - who.At("leg1u"))));
            if ((hit = who.DressInBody()) != null) frame = $" (frame {k})";
        }
        Check(hit == null, $"-- walking{frame}: its dress clears its body, the thighs up to {widest:F0} degrees apart{Into(who, hit)}");
        who.Rig.Drive(new Wildlife.Gesture());
    }

    /// <summary>The walks' clock: it only goes on (a rig posed from a clock gone back stands still).</summary>
    static float _walkClock = 1000f;

    /// <summary>A walk, m/s.</summary>
    const float Pace = 1.4f;

    /// <summary>The body's dress, as posed, clears its body outside the hips' and knees' hinges (<see cref="Sitter.DressInBody"/>).</summary>
    static void Dressed(Sitter who, string what)
    {
        var hit = who.DressInBody();
        Check(hit == null, $"-- {what}: its dress clears its body (hinges: hips {who.Hinge("leg0u") * 100f:F1}, {who.Hinge("leg1u") * 100f:F1}, knees {who.Hinge("leg0l") * 100f:F1}, {who.Hinge("leg1l") * 100f:F1} (a {who.Depths("leg1l").A * 100f:F2}, b {who.Depths("leg1l").B * 100f:F2}, bent {Mathf.RadToDeg(who.Bend("leg1l")):F1} degrees), neck {who.Hinge("head") * 100f:F1} cm){Into(who, hit)}");
    }

    static string Into(Sitter who, (string Dress, string Into, Vector3 At, float FromJoint, float Hinge)? hit) =>
        hit is var (dress, into, at, from, hinge) ? $"; the dress on its {dress} into its {into} at ({at.X:F3}, {at.Y:F3}, {at.Z:F3}) in that one's frame, {(float.IsInfinity(from) ? "not at a joint" : $"{from * 100f:F2} cm from the joint's axis, its hinge {hinge * 100f:F2} cm")}{(Sitter.Joint(dress, into) is string j ? $", bent {Mathf.RadToDeg(who.Bend(j)):F1} degrees (a {who.Depths(j).A * 100f:F2}, b {who.Depths(j).B * 100f:F2} cm)" : "")}" : "";

    /// <summary>The chair's anchor on its test floor.</summary>
    public static readonly S.Int3 Anchor = new(0, 1, 0);

    /// <summary>A floor of base blocks round a sleeper's core with the chair on it, turned this many quarter turns, stood clear of the ground near a site (also the screenshots').</summary>
    public static Vessel Floor(Game.Game game, S.BlockType type, Vector3 site, int turns, int style = 0)
    {
        S.Catalogue cat = game.Zone.Data.Catalogue;
        var s = new S.Structure(cat) { Name = $"Seat {type.Id}" };
        S.BlockType floor = cat.Type("base-block");
        for (int x = -6; x <= 6; x++)
            for (int z = -6; z <= 6; z++)
                if (x != -6 || z != -6) s.Set(new S.Int3(x, 0, z), S.Building.Make(s, floor));
        // One core: the block shown, where it is one; else a sleeper's in the corner, as a base they found is (its chairs theirs to sit in).
        if (type == cat.CoreType) s.Set(new S.Int3(-6, 0, -6), S.Building.Make(s, floor));
        else s.SetCore(new S.Int3(-6, 0, -6), S.Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.Set(Anchor, S.Building.Make(s, type, null, S.Orientations.Rotate(S.Orientations.Identity, 1, turns), style));
        s.DirtyChunks.Clear();
        float highest = float.MinValue;
        for (int i = -8; i <= 8; i += 2)
            for (int k = -8; k <= 8; k += 2) highest = MathF.Max(highest, game.Zone.Grounds.Natural(site.X + i, site.Z + k));
        site.Y = highest + 2f;
        return Vessel.SpawnBase(game.Zone, s, (site + Vector3.Up * (s.Grid.CellSize * 0.5f + 0.05f)).ToNumerics(), 0f);
    }

    /// <summary>Seated in a chair on its own floor, turned this many quarter turns: the checks.</summary>
    IEnumerable<int> Sit(S.BlockType type, int style, Vector3 site, int turns)
    {
        _game.Survivor.PlaceOutside((site + new Vector3(0f, 3f, -10f)).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        Vessel v = Floor(_game, type, site, turns, style);
        type = type.Styles?[style] ?? type; // as it is drawn
        S.Structure s = v.Structure;
        S.Int3 anchor = Anchor;
        S.Block block = s.Get(anchor);
        float cell = s.Grid.CellSize;
        foreach (int x in _drive.Wait(20)) yield return x;
        // Standing, the first-person eye is the walker's, as before T7.2; how far the drawn face's eye is from it.
        {
            Node3D standingHead = (Node3D)_game.Figure.FindChild("head", true, false);
            Wildlife.Figure f = CharacterModel.Sitter.Rig.Species.Figure;
            MeshInstance3D headMesh = Meshes(standingHead).First();
            Vector3 face = headMesh.GlobalTransform * headMesh.GetAabb().GetCenter() - standingHead.GlobalBasis.Z.Normalized() * f.HeadRadius;
            Basis look = _game.Camera.GlobalBasis.Orthonormalized();
            Vector3 off = face - _game.Camera.GlobalPosition;
            GD.Print($"  standing: the drawn face's eye is {off.Dot(look.Y) * 100f:F1} cm up, {-off.Dot(look.Z) * 100f:F1} cm ahead, {off.Dot(look.X) * 100f:F1} cm right of the walker's eye (the first-person camera, level {Mathf.RadToDeg(_game.Survivor.Pitch):F0} degrees)");
            Vector3 joint = standingHead.GlobalPosition - _game.Camera.GlobalPosition;
            GD.Print($"  standing: the walker's eye is {_game.Camera.GlobalPosition.Y - _game.Survivor.WorldFeet.Y:F3} m over the feet, the head's joint {joint.Length():F3} m from it ({joint.Dot(look.Y) * 100f:F1} cm up, {-joint.Dot(look.Z) * 100f:F1} cm ahead), the drawn head's middle {(headMesh.GlobalTransform * headMesh.GetAabb().GetCenter() - _game.Camera.GlobalPosition).Length():F3} m from it");
        }
        v.TakeChair(anchor);
        Check(_game.Survivor.Sit(v), $"-- {type.Name} ({type.StyleName}), {type.Size.X}x{type.Size.Y}x{type.Size.Z}, turned {turns * 90} degrees: seated");
        foreach (int x in _drive.Wait(2)) yield return x; // the game switches the view on its next frame
        Check(_game.ThirdPerson, "sitting down goes to the chase view");
        _game.ThirdPerson = false; // V: the chair's own eye, for the checks below
        foreach (int x in _drive.Wait(40)) yield return x;

        // The part's box and frame, structure-local metres; points of the figure brought into it.
        Vector3 centre = s.CentreOf(anchor, block).ToGodot() * cell, half = S.Footprint.WorldSize(type, block.Rot).ToVector3().ToGodot() * cell * 0.5f;
        Basis chair = v.ChairBasis;
        Transform3D toLocal = v.DrawTransform.AffineInverse();
        Vector3 seat = v.Seat.Value.ToGodot();
        Node3D figure = _game.Figure;
        var meshes = Meshes(figure).ToList();
        Node3D body = (Node3D)figure.FindChild("body", true, false), head = (Node3D)figure.FindChild("head", true, false);
        var headMeshes = Meshes(head).ToList();
        IEnumerable<Vector3> Corners(MeshInstance3D m)
        {
            Aabb a = m.GetAabb();
            for (int i = 0; i < 8; i++) yield return toLocal * (m.GlobalTransform * a.GetEndpoint(i));
        }
        float Height(Vector3 local) => (local - seat).Dot(chair.Y); // up the chair from its seat point

        Camera3D cam = _game.Camera;
        Check(figure.Visible && cam.GetCullMaskValue(CharacterModel.BodyLayer) && !cam.GetCullMaskValue(CharacterModel.HeadLayer)
              && meshes.Except(headMeshes).All(m => (m.Layers & cam.CullMask) != 0) && headMeshes.All(m => (m.Layers & cam.CullMask) == 0),
            "first person: the figure is drawn for the player's camera, all but its head");
        // Looking down from the seat (50 degrees), the view takes in the lap and the legs.
        float pitch = _game.Survivor.Pitch;
        _game.Survivor.Pitch = -0.9f;
        foreach (int x in _drive.Wait(2)) yield return x;
        var legs = meshes.Where(m => m.Name.ToString().StartsWith("leg")).ToList();
        int seen = legs.Count(m => cam.IsPositionInFrustum(m.GlobalTransform * m.GetAabb().GetCenter()));
        Check(seen == legs.Count, $"looking down from the seat, the view takes in its legs ({seen} of {legs.Count} leg pieces in view)");
        _game.Survivor.Pitch = pitch;
        foreach (int x in _drive.Wait(2)) yield return x;
        MeshInstance3D nearest = meshes.Except(headMeshes).MinBy(m => Gap(m.GlobalTransform * m.GetAabb(), cam.GlobalPosition));
        float closest = Gap(nearest.GlobalTransform * nearest.GetAabb(), cam.GlobalPosition);
        Check(closest > cam.Near, $"the eye is in nothing drawn: the nearest drawn piece ({nearest.Name}) is {closest:F2} m off (near plane {cam.Near:F2})");

        Vector3 hips = toLocal * body.GlobalPosition;
        Vector3 across = hips - seat - chair.Y * Height(hips);
        Check(MathF.Abs(Height(hips) - v.Sitter.Rise) < Near && across.Length() < Near, $"its hips are on the seat: {Height(hips):F3} m over it, as the sit rule has them ({v.Sitter.Rise:F3}), {across.Length() * 100f:F0} cm to the side of its point");
        var feet = meshes.Where(m => m.Name.ToString() is "leg0f" or "leg1f").ToList();
        float sole = feet.SelectMany(Corners).Min(Height) + v.SeatDrop;
        Check(feet.Count == 2 && sole >= -0.0001f, $"its feet are on the chair's floor {v.SeatDrop:F2} m under the seat, or hang clear of it ({sole * 100f:F1} cm over it)");
        Vector3 eye = v.DrawTransform * v.Eye.ToGodot();
        // Over the chest's front, not behind it: the padded suit's chest would hide the lap from an eye over the spine.
        float ahead = (hips - toLocal * cam.GlobalPosition).Dot(chair.Z);
        Vector3 toHead = toLocal * head.GlobalPosition - toLocal * cam.GlobalPosition;
        // The view down passes the chest to the lap: a sight line from the eye to each knee crosses nothing of the torso.
        MeshInstance3D torso = meshes.First(m => m.Name == "body");
        var chest = Sitter.Faces(torso.Mesh, torso.GlobalTransform).ToList();
        int clear = meshes.Where(m => m.Name.ToString() is "leg0l" or "leg1l").Count(m => !chest.Any(tri => Sitter.Crosses(cam.GlobalPosition, m.GlobalPosition, tri)));
        Check(clear == 2, $"the view down from the eye passes the chest to the lap ({clear} of 2 sight lines to the knees clear; the eye {ahead:F3} m ahead of the hips, the head {toHead.Length():F3} m from it, {toHead.Dot(chair.Y):F3} up)");
        Check(cam.GlobalPosition.DistanceTo(eye) < Near, $"the camera is at the chair's eye point ({cam.GlobalPosition.DistanceTo(eye) * 100f:F1} cm off)");

        bool Inside(Vector3 p, float margin) => Mathf.Abs(p.X - centre.X) <= half.X + margin && Mathf.Abs(p.Y - centre.Y) <= half.Y + margin && Mathf.Abs(p.Z - centre.Z) <= half.Z + margin;

        // The cockpit screen stands on the chair's own console: its bezel's foot on the console's top, nothing of it
        // under that, inside the chair's cells, ahead of the eye and turned to it.
        var screen = _game.Console.Screen;
        Transform3D onChair = toLocal * screen.GlobalTransform;
        Vector2 rim = screen.SizeMeters / 2f + Vector2.One * screen.Bezel;
        var bezel = new List<Vector3>();
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sy in new[] { -1f, 1f })
                foreach (float sz in new[] { -0.052f, -0.002f }) bezel.Add(onChair * new Vector3(sx * rim.X, sy * rim.Y, sz));
        Vector3 edge = v.ConsoleEdge.ToGodot();
        float under = bezel.Min(p => (p - edge).Dot(chair.Y)), foot = (onChair * new Vector3(0f, -rim.Y, -0.052f)).DistanceTo(edge);
        float facing = onChair.Basis.Z.Normalized().Dot((v.Eye.ToGodot() - onChair.Origin).Normalized()), before = (onChair.Origin - v.Eye.ToGodot()).Dot(chair.Z);
        // The pilot sees the whole screen over its knees and hands: a sight line from the eye to each of its corners crosses nothing drawn of the body.
        var bodyFaces = meshes.Except(headMeshes).SelectMany(m => Sitter.Faces(m.Mesh, m.GlobalTransform)).ToList();
        var corners = new[] { -1f, 1f }.SelectMany(sx => new[] { -1f, 1f }.Select(sy => screen.GlobalTransform * new Vector3(sx * screen.SizeMeters.X / 2f, sy * screen.SizeMeters.Y / 2f, 0f))).ToList();
        int open = corners.Count(c => !bodyFaces.Any(tri => Sitter.Crosses(cam.GlobalPosition, c, tri)));
        // (Where the eye was before T7.2: the chair look's own eye point, in the chair's frame.)
        Vector3 was = StructureBridge.EyePoint(s, anchor, block).ToGodot(), moved = toLocal * cam.GlobalPosition - was;
        Check(open == corners.Count, $"the view takes in the whole cockpit screen over the knees and hands ({open} of {corners.Count} sight lines to its corners clear; " +
            $"the eye {moved.Dot(chair.Y) * 100f:F1} cm up, {moved.Dot(-chair.Z) * 100f:F1} cm ahead and {moved.Dot(chair.X) * 100f:F1} cm right of the chair's old eye point, " +
            $"which is {(was - toLocal * head.GlobalPosition).Length():F3} m from the head's joint and {meshes.Except(headMeshes).Min(m => Gap(m.GlobalTransform * m.GetAabb(), toLocal.AffineInverse() * was)):F2} m from the nearest drawn piece's box)");
        Check(_game.Console.Visible && under > -0.005f && foot < 0.01f && bezel.All(p => Inside(p, 0.01f)) && before < 0f && facing > 0.95f,
            $"the cockpit screen stands on the chair's console: its foot {foot * 100f:F1} cm off the console's edge, its lowest corner {under * 100f:F1} cm over the console's top, " +
            $"{-before:F2} m ahead of the eye and turned to it ({facing:F3}), inside the chair's cells");
        // Nothing floats in a seat (owner, 13 Nov): every part and detail piece of the chair and the console screen
        // reaches the floor through pieces it touches; the block's bottom stands on the test floor.
        var pieces = type.Parts.Concat(type.Detail).Select((p, i) => (name: $"{(i < type.Parts.Count ? "part" : "detail")} {i} {p.Style}", box: PartBox(s, anchor, block, p)))
            .Append((name: "console screen", box: BoxOf(bezel))).ToList();
        float bottom = (centre - half).Y;
        var grounded = pieces.Where(q => q.box.Position.Y < bottom + 0.005f).ToList();
        for (bool grew = true; grew;)
        {
            var next = pieces.Except(grounded).Where(q => grounded.Any(g => g.box.Grow(0.005f).Intersects(q.box))).ToList();
            grounded.AddRange(next);
            grew = next.Count > 0;
        }
        var floating = pieces.Except(grounded).Select(q => q.name).ToList();
        Check(floating.Count == 0, $"nothing floats in the seat: all {pieces.Count} pieces (parts, detail, console screen) stand on the floor through what they touch{(floating.Count > 0 ? "; floating: " + string.Join(", ", floating) : "")}");
        var headCorners = headMeshes.SelectMany(Corners).ToList();
        float top = chair.Y.Dot(centre - seat) + MathF.Abs(chair.Y.Dot(half)) - headCorners.Max(Height);
        Check(headCorners.All(p => Inside(p, 0f)) && top > 0.05f, $"its head is inside the part, {top:F2} m under its top");
        var out_ = meshes.Where(m => Corners(m).Any(p => !Inside(p, 0.01f))).Select(m => m.Name.ToString()).Distinct().ToList();
        Check(out_.Count == 0, $"nothing of the figure pokes out of the part's {type.Size.X}x{type.Size.Y}x{type.Size.Z} cells{(out_.Count > 0 ? ": " + string.Join(", ", out_) : "")}");
        Check(!_game.Hands.Visible, "the first-person hands stay down: the figure's own arms rest on its lap");
        Transform3D drawn = toLocal * figure.GlobalTransform;
        CharacterModel.Sitter.Pose(v.SeatDrop, v.Sitter);
        // (Its fine detail is drawn merged, pieces from all over the chair in one: each of its faces is judged alone.)
        pieces = type.Parts.Select((p, i) => (name: $"part {i} {p.Style}", box: PartBox(s, anchor, block, p)))
            .Concat(type.Detail.SelectMany((p, i) => p.Polygons.Select(q => (name: $"detail {i} {p.Style}", box: FaceBox(s, anchor, block, q)))))
            .Append((name: "console screen", box: BoxOf(bezel))).ToList();
        Passes(CharacterModel.Triangles(figure).Select(t => t.Select(p => drawn * p).ToArray()).ToList(), new List<Vector3[]>(), pieces, toLocal * figure.GlobalTransform, "nothing of the sitter passes into the chair or into itself", v.Sitter, CharacterModel.Sitter);

        _game.ThirdPerson = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(cam.GetCullMaskValue(CharacterModel.BodyLayer) && cam.GetCullMaskValue(CharacterModel.HeadLayer), "third person: the whole figure, head and all");
        _game.ThirdPerson = false;
        _game.Survivor.StandUp();
        foreach (int x in _drive.Wait(5)) yield return x;
        Check(!cam.GetCullMaskValue(CharacterModel.BodyLayer), "stood up, on foot in first person, the body is left out again");
    }

    static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        if (n is MeshInstance3D m) yield return m;
        foreach (Node c in n.GetChildren())
            foreach (MeshInstance3D d in Meshes(c)) yield return d;
    }

    static Aabb BoxOf(IEnumerable<Vector3> points)
    {
        var box = new Aabb(points.First(), Vector3.Zero);
        foreach (Vector3 p in points) box = box.Expand(p);
        return box;
    }

    /// <summary>How far a point is from a box (0 inside it).</summary>
    static float Gap(Aabb box, Vector3 p) => (p - p.Clamp(box.Position, box.End)).Length();
}
