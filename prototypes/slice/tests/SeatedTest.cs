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
/// part boxes, none overlapping (owner: nothing passes through shapes).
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
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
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
        var rng = new Random();
        foreach (S.BlockType chair in chairs)
        {
            site += new Vector3(18f, 0f, 0f);
            foreach (int x in Sit(chair, site, rng.Next(4))) yield return x;
        }
        var seats = chairs.Concat(cat.Types.Where(t => t?.Living?.Roles.Contains("seat") == true)).ToList();
        GD.Print("the sitter: the sleeper");
        foreach (S.BlockType seat in seats) Bare(cat, seat, rng.Next(4), CharacterModel.Sitter);
        Desk(cat, CharacterModel.Sitter);
        // At a desk, the tallest anyone is (owner, 13 Dec, PLANNING: checked against the tallest human the people code can roll), in everyday dress.
        Wildlife.Species tallest = End(Person(rng, Wildlife.Sex.Male), true, 1f);
        GD.Print($"the sitter: {tallest.Id}, {tallest.Figure.Height:F2} m, build {tallest.Figure.Build:F2}, padding {tallest.Figure.Padding:F2}");
        Desk(cat, Sitter.Of(tallest));
        foreach (Wildlife.Species body in Bodies(rng))
        {
            Sitter person = Sitter.Of(body);
            Wildlife.Figure f = body.Figure;
            GD.Print($"the sitter: {body.Id}, a {f.Sex} {f.Role}, {f.Height:F2} m, build {f.Build:F2}, padding {f.Padding:F2}");
            foreach (S.BlockType seat in seats) Bare(cat, seat, rng.Next(4), person);
        }
        Packed(cat, chairs.Concat(seats.Where(t => t.Id == "seat")).Distinct(), Person(rng));
    }

    /// <summary>
    /// The bodies seated (owner, 13 Dec: "use a regular default human npc model"), short to tall: the smallest and the biggest grown
    /// human the people code can roll (its height, leg, build, shoulder and hip ends, the bulkiest dress), one rolled as it rolls them
    /// but in the bulkiest dress, and four rolled as it rolls them.
    /// </summary>
    internal static List<Wildlife.Species> Bodies(Random rng)
    {
        Wildlife.Species bulky = Person(rng), dressed = bulky.Copy();
        dressed.Figure = bulky.Figure.Clone();
        dressed.Figure.Padding = Bulkiest;
        dressed.Figure.Measure();
        dressed.Id = bulky.Id + "-bulkiest";
        var list = new List<Wildlife.Species> { End(Person(rng, Wildlife.Sex.Female), false, 1f), End(Person(rng, Wildlife.Sex.Male), true, Bulkiest), dressed };
        for (int i = 0; i < 4; i++) list.Add(Person(rng));
        return list;
    }

    /// <summary>The bulkiest dress the people code puts on anyone: its padding (wildlife.json's most, 1.3, and three layers over it, PeopleGenerator.Layer).</summary>
    const float Bulkiest = 1.3f + 0.17f;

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
    /// at least 1 cm clear.
    /// </summary>
    static void Desk(S.Catalogue cat, Sitter who)
    {
        var s = new S.Structure(cat) { Name = "desk" };
        var (da, db) = LivingTest.At(s, cat.Type("desk-1x1x1"), new S.Int3(0, 1, 1), LivingTest.Facing(S.Dir.NegZ));
        s.Set(da, db);
        var (sa, sb) = LivingTest.At(s, cat.Type("seat"), new S.Int3(0, 1, 0), LivingTest.Facing(S.Dir.PosZ));
        s.Set(sa, sb);
        var (place, tris, drop, pose, fits) = Seat(s, sa, sb, who, "a seat at a desk", (da, db));
        if (!fits) return;
        S.BlockType look = s.LookOf(db);
        var boxes = look.Parts.Concat(look.Detail).Select((p, i) => (name: $"desk part {i}", box: PartBox(s, da, db, p))).ToList();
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
        Check(gap >= 0.01f, $"-- at the desk: its legs {gap * 100f:F1} cm under {closest} at the closest, its knees' top {knee:F3} m and its forearms' and hands' {hands:F3} m over the floor (hips {pose.Rise:F3} m over the seat, thighs down {pose.Tilt * 180f / MathF.PI:F1} degrees)");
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
            Vector3 x = Bare(cat, seat, 0, a), y = Bare(cat, seat, 0, b);
            float ahead = new Vector2(x.X - y.X, x.Z - y.Z).Length();
            Check(ahead > 0.01f && ahead <= depth + 0.01f, $"-- {seat.Name}: a pack up to {depth * 100f:F1} cm deep sits the hips {ahead * 100f:F1} cm forward (no further than the pack is deep where the seat's back meets it)");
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
    static Vector3 Bare(S.Catalogue cat, S.BlockType type, int turns, Sitter who)
    {
        var s = new S.Structure(cat) { Name = type.Id };
        var (anchor, block) = LivingTest.At(s, type, Anchor, S.Orientations.Rotate(S.Orientations.Identity, 1, turns));
        s.Set(anchor, block);
        return Seat(s, anchor, block, who, $"{type.Name}, turned {turns * 90} degrees").place * who.At("body");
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
        var boxes = new[] { (anchor, block) }.Concat(near).SelectMany(q => s.LookOf(q.block).Parts.Concat(s.LookOf(q.block).Detail).Select((p, i) => (name: $"{s.LookOf(q.block).Id} part {i}", box: PartBox(s, q.anchor, q.block, p)))).ToList();
        string eye = "";
        if (Vessel.IsChair(look))
        {
            Vector3 at = place * who.Eye, hips = place * who.At("body"), head = place * who.At("head");
            eye = $"; the eye {(hips - at).Dot(turn.Z):F3} m ahead of the hips, the head {(head - at).Length():F3} m from it ({(head - at).Dot(turn.Y):F3} up)";
        }
        if (who == CharacterModel.Sitter) Check(fits, $"-- {what}: the sleeper fits it");
        Passes(tris, boxes, fits ? $"-- {what}: nothing of the sitter passes into it or into itself{eye}" : $"-- {what}: the sitter doesn't fit it, so it is refused the seat", pose, who, fits);
        return (place, tris, drop, pose, fits);
    }

    /// <summary>A part's box, structure-local metres (the tightest box a part has: its own bounds).</summary>
    static Aabb PartBox(S.Structure s, S.Int3 anchor, S.Block block, S.Part p) => BoxOf(Enumerable.Range(0, 8)
        .Select(c => s.PointOf(anchor, block, new System.Numerics.Vector3((c & 1) == 0 ? p.Min.X : p.Max.X, (c & 2) == 0 ? p.Min.Y : p.Max.Y, (c & 4) == 0 ? p.Min.Z : p.Max.Z)).ToGodot() * s.Grid.CellSize));

    /// <summary>
    /// Nothing passes through shapes (owner): not one of the body's triangles passes into any of the seat's part boxes, by
    /// separating axes; touching is not passing in, so the overlap allowed is none. A body the seat refused (<see cref="Vessel.Fits"/>)
    /// is one that would pass into it.
    /// </summary>
    static void Passes(List<Vector3[]> tris, List<(string name, Aabb box)> boxes, string what, SitPose pose, Sitter who, bool fits = true)
    {
        // Into the seat, and (owner, 13 Dec: the arms buried in a bulky coat) into itself: the arms into its torso and thighs, as the measuring body is posed.
        var into = boxes.Where(q => tris.Any(t => Sitter.Into(t, q.box))).Select(q => q.name)
            .Concat(new[] { 0, 1 }.SelectMany(side => who.Touching(side).Select(h => $"its own {h.Piece} by its {h.By} (at {h.At.X:F2}, {h.At.Y:F2}, {h.At.Z:F2} in the {h.Piece})"))).ToList();
        string rests = (pose.Rest0 != null ? 1 : 0) + (pose.Rest1 != null ? 1 : 0) is int n and > 0 ? $", {n} forearm{(n > 1 ? "s" : "")} on the armrests" : ", hands on the thighs";
        Check(fits == (into.Count == 0), $"{what}{rests}: {tris.Count} triangles against {boxes.Count} boxes, hips {pose.Rise:F3} m over the seat, thighs down {pose.Tilt * 180f / MathF.PI:F1} degrees{(pose.Swing > 0f ? $", shins swung {pose.Swing * 180f / MathF.PI:F1} degrees forward" : "")}{(into.Count > 0 ? "; into " + string.Join(", ", into) : "")}");
    }

    /// <summary>The chair's anchor on its test floor.</summary>
    public static readonly S.Int3 Anchor = new(0, 1, 0);

    /// <summary>A floor of base blocks round a core with the chair on it, turned this many quarter turns, stood clear of the ground near a site (also the screenshots').</summary>
    public static Vessel Floor(Game.Game game, S.BlockType type, Vector3 site, int turns)
    {
        S.Catalogue cat = game.Zone.Data.Catalogue;
        var s = new S.Structure(cat) { Name = $"Seat {type.Id}" };
        S.BlockType floor = cat.Type("base-block");
        for (int x = -6; x <= 6; x++)
            for (int z = -6; z <= 6; z++) s.Set(new S.Int3(x, 0, z), S.Building.Make(s, x == -6 && z == -6 ? cat.CoreType : floor));
        s.Set(Anchor, S.Building.Make(s, type, null, S.Orientations.Rotate(S.Orientations.Identity, 1, turns)));
        s.DirtyChunks.Clear();
        float highest = float.MinValue;
        for (int i = -8; i <= 8; i += 2)
            for (int k = -8; k <= 8; k += 2) highest = MathF.Max(highest, game.Zone.Grounds.Natural(site.X + i, site.Z + k));
        site.Y = highest + 2f;
        return Vessel.SpawnBase(game.Zone, s, (site + Vector3.Up * (s.Grid.CellSize * 0.5f + 0.05f)).ToNumerics(), 0f);
    }

    /// <summary>Seated in a chair on its own floor, turned this many quarter turns: the checks.</summary>
    IEnumerable<int> Sit(S.BlockType type, Vector3 site, int turns)
    {
        _game.Survivor.PlaceOutside((site + new Vector3(0f, 3f, -10f)).ToNumerics());
        foreach (int x in _drive.Wait(20)) yield return x;
        Vessel v = Floor(_game, type, site, turns);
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
        }
        v.TakeChair(anchor);
        Check(_game.Survivor.Sit(v), $"-- {type.Name}, {type.Size.X}x{type.Size.Y}x{type.Size.Z}, turned {turns * 90} degrees: seated");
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
        Passes(CharacterModel.Triangles(figure).Select(t => t.Select(p => drawn * p).ToArray()).ToList(), pieces, "nothing of the sitter passes into the chair or into itself", v.Sitter, CharacterModel.Sitter);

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
