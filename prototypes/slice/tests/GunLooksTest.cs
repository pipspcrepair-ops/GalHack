using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GalHack.Arms;
using GalHack.Testing;
using Godot;
using Slice.Arms;
using Slice.Game;
using Slice.Player;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The drawn hand guns (<see cref="GunDrawings"/>), each near and as others carry it: its muzzle, its barrel's line and its grip where
/// every shot and every hand has them (the places the guns had before they were drawn), a bore in what fires something solid and a lens
/// in a laser, few enough triangles for a crowd, an outline of its own, and hands on it: the sleeper's two, and those of fresh people of
/// many sizes and dress who carry it. No world is loaded: the people are rolled for the run's kind of world, its warmth and strangeness.
/// </summary>
public partial class GunLooksTest : Node
{
    /// <summary>Each gun's muzzle in its own frame, m (the grip's top the origin, the barrel along -Z), as they were on 28 Dec before the drawings; a shot starts there, and the barrel's own line is its sight line.</summary>
    static readonly Dictionary<string, Vector3> Muzzles = new()
    {
        ["tack-pistol"] = new(0f, 0.0582f, -0.2080f), ["line-rifle"] = new(0f, 0.0636f, -0.4510f), ["pump-scattergun"] = new(0f, 0.0718f, -0.4538f), ["break-launcher"] = new(0f, 0.0800f, -0.3490f),
        ["shoulder-tube"] = new(0f, 0.0900f, -0.7038f), ["prox-mine"] = new(0f, 0.0300f, -0.1300f), ["stage-rifle"] = new(0f, 0.0580f, -0.6110f), ["fork-gun"] = new(0f, 0.0609f, -0.3688f),
        ["hornet-hive"] = new(0f, 0.0890f, -0.1200f), ["wormspitter"] = new(0f, 0.0810f, -0.2040f), ["bend-rounds"] = new(0f, 0.0559f, -0.3662f), ["pressure-thrower"] = new(0f, 0.0673f, -0.4614f),
        ["ball-musket"] = new(0f, 0.0695f, -0.5490f), ["crank-crossbow"] = new(0f, 0.0582f, -0.3938f), ["hunting-bow"] = new(0f, 0.0536f, -0.1794f), ["beam-rifle"] = new(0f, 0.0580f, -0.4710f),
        ["beam-pistol"] = new(0f, 0.0538f, -0.2042f),
    };

    /// <summary>Those with nothing round their line at the muzzle: an arrow or a bolt on its string, a mine, a fork's open prongs.</summary>
    static readonly string[] Open = { "hunting-bow", "crank-crossbow", "prox-mine", "fork-gun" };

    /// <summary>Those a shot leaves by a bore, and the lasers, which have none.</summary>
    static readonly string[] Bored = { "tack-pistol", "line-rifle", "pump-scattergun", "break-launcher", "stage-rifle", "bend-rounds", "pressure-thrower", "ball-musket" }, Lasers = { "beam-rifle", "beam-pistol" };

    /// <summary>The living ones: a mouth, not a barrel. What they spit starts behind the fangs, and the fangs stand past it, m.</summary>
    static readonly string[] Mouths = { "hornet-hive", "wormspitter" };
    const float Fangs = 0.06f;

    /// <summary>The most triangles a gun may have: in the hand before the eye, and in anyone else's.</summary>
    const int MostNear = 7000, MostHung = 2400;

    public override void _Ready()
    {
        Backstop.Limit(5);
        Slice.Boot.ResourceMount.Mount();
        Weapons.GameDraws = _ => true;
        try { Lit(); Drawn(); Hands(); Tools(); Others(); }
        catch (Exception e) { Fail($"the run threw: {e}"); }
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Backstop.Quit(this, Failures == 0 ? 0 : 1);
    }

    static string Say(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    static IEnumerable<WeaponDef> Guns => GunModel.Rows.All.Where(d => GunDrawings.Has(d.Id));

    /// <summary>A model's faces in its own frame, three corners each.</summary>
    static Vector3[] Faces(Node3D root)
    {
        var all = root.GetChildren().OfType<MeshInstance3D>().SelectMany(m => m.Mesh.GetFaces().Select(v => m.Transform * v)).ToArray();
        root.Free();
        return all;
    }

    /// <summary>How far along a ray it first meets a face, from either side of it; infinite when it meets none.</summary>
    static float Meets(Vector3[] faces, Vector3 from, Vector3 way)
    {
        float near = float.PositiveInfinity;
        for (int i = 0; i < faces.Length; i += 3)
            if (Geometry3D.RayIntersectsTriangle(from, way, faces[i], faces[i + 1], faces[i + 2]) is { VariantType: Variant.Type.Vector3 } at)
                near = MathF.Min(near, (at.AsVector3() - from).Dot(way));
        return near;
    }

    /// <summary>How far a point is from the nearest face.</summary>
    static float Off(Vector3[] faces, Vector3 p)
    {
        float near = float.PositiveInfinity;
        for (int i = 0; i < faces.Length; i += 3) near = MathF.Min(near, p.DistanceTo(OnFace(p, faces[i], faces[i + 1], faces[i + 2])));
        return near;
    }

    static Vector3 OnFace(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 n = (b - a).Cross(c - a);
        if (n.LengthSquared() > 1e-18f)
        {
            n = n.Normalized();
            Vector3 q = p - n * (p - a).Dot(n);
            if ((b - a).Cross(q - a).Dot(n) >= 0f && (c - b).Cross(q - b).Dot(n) >= 0f && (a - c).Cross(q - c).Dot(n) >= 0f) return q;
        }
        return new[] { (a, b), (b, c), (c, a) }.Select(e => Geometry3D.GetClosestPointToSegment(p, e.Item1, e.Item2)).MinBy(q => q.DistanceSquaredTo(p));
    }

    /// <summary>In play every surface has the sky's and the lamps' light worked into its shader (SkyLit); one that then fails to compile draws nothing, and only the log says so.</summary>
    static void Lit()
    {
        foreach (var (which, m) in new[] { ("in the hand", GunFinish.Held), ("as others carry them", GunFinish.Hung), ("whose lamps light in turn", GunFinish.Stage()), ("whose lamps take a tool's colour", GunFinish.Lens()) })
        {
            Slice.Surface.SkyLit.Patch(m);
            Check(m.Shader.Code.Contains("sky_fresnel") && m.Shader.GetShaderUniformList().Any(u => u.AsGodotDictionary()["name"].AsString() == "glow"), $"the surface of the guns {which} still compiles with the world's light worked in");
        }
    }

    void Drawn()
    {
        Check(Guns.Count() == Muzzles.Count && Guns.All(d => Muzzles.ContainsKey(d.Id)), $"every hand gun is drawn and held to the places it had ({Guns.Count()} drawn)");
        var outlines = new Dictionary<string, bool[]>();
        foreach (WeaponDef def in Guns)
        {
            Vector3 was = Muzzles[def.Id];
            foreach (bool near in new[] { true, false })
            {
                GunModel.Built b = GunModel.Build(def, near);
                Vector3 muzzle = b.Muzzle.Position;
                Vector3[] faces = Faces(b.Root);
                string which = $"the {def.Id} {(near ? "in the hand" : "as others carry it")}";
                Check(muzzle.DistanceTo(was) < 0.0005f, Say($"{which} has its muzzle where it was ({muzzle.DistanceTo(was) * 1000f:F2} mm off)"));
                int triangles = faces.Length / 3;
                Check(triangles <= (near ? MostNear : MostHung), $"{which} is light enough to draw ({triangles} triangles)");
                // The barrel's own line: what is drawn at the muzzle stands evenly round it, and ends there.
                var end = faces.Where(v => v.Z < was.Z + 0.03f && MathF.Abs(v.X) < 0.06f && MathF.Abs(v.Y - was.Y) < 0.06f).ToArray();
                Vector2 middle = end.Length == 0 ? Vector2.Inf : new Vector2(end.Min(v => v.X) + end.Max(v => v.X), end.Min(v => v.Y) + end.Max(v => v.Y)) / 2f - new Vector2(was.X, was.Y);
                float past = was.Z - (end.Length == 0 ? 0f : end.Min(v => v.Z));
                Check(Open.Contains(def.Id) || middle.Length() < 0.012f && past > -0.02f && past < (Mouths.Contains(def.Id) ? Fangs : 0.02f), Say($"{which} has its barrel on its sight line and ending at its muzzle ({middle.Length() * 1000f:F1} mm off the line, {past * 1000f:F1} mm past it)"));
                float deep = Meets(faces, new Vector3(was.X, was.Y, was.Z - 0.1f), Vector3.Back) - 0.1f;
                Check(!Bored.Contains(def.Id) || deep > 0.015f, Say($"{which} has a hole down its barrel ({deep * 1000f:F0} mm)"));
                Check(!Lasers.Contains(def.Id) || deep < 0.01f, Say($"{which} has a lens and no hole ({deep * 1000f:F0} mm)"));
                // The grip: something to close a hand on from either side, a hand's half breadth under its top (a mine is held flat on the palm).
                Vector3 grip = def.Id == "hunting-bow" ? new(0f, -0.01f, -0.012f) : def.Id == "prox-mine" ? Vector3.Zero : new(0f, -0.05f, 0.016f);
                // (A closed hand is wider than one line: the thickest of three across its breadth, as a musket's wrist rakes back.)
                float Side(Vector3 way) => new[] { 0f, 0.012f, 0.024f }.Max(back => 0.2f - Meets(faces, grip + Vector3.Back * back + way * 0.2f, -way));
                float left = Side(Vector3.Left), right = Side(Vector3.Right);
                Check(left > 0.008f && right > 0.008f && MathF.Max(left, right) < (def.Id == "prox-mine" ? 0.075f : 0.03f), Say($"{which} has its grip in the hand ({left * 1000f:F0} and {right * 1000f:F0} mm to its sides)"));
                if (near) outlines[def.Id] = Outline(faces);
            }
        }
        string alike = "";
        float most = 0f;
        foreach (string a in outlines.Keys)
            foreach (string b in outlines.Keys.Where(k => string.CompareOrdinal(k, a) > 0))
            {
                int both = 0, either = 0;
                for (int i = 0; i < outlines[a].Length; i++) { if (outlines[a][i] && outlines[b][i]) both++; if (outlines[a][i] || outlines[b][i]) either++; }
                if (both / (float)either > most) (most, alike) = (both / (float)either, $"{a} and {b}");
            }
        Check(most is > 0.2f and < 0.85f, Say($"each gun has an outline of its own from the side, whatever its size (the two most alike share {most:P0} of theirs: {alike})"));
    }

    /// <summary>A gun's outline from its side, filling the same square whatever its size.</summary>
    static bool[] Outline(Vector3[] faces)
    {
        const int N = 96;
        var seen = new bool[N * N];
        float z0 = faces.Min(v => v.Z), z1 = faces.Max(v => v.Z), y0 = faces.Min(v => v.Y), k = (N - 1) / MathF.Max(z1 - z0, faces.Max(v => v.Y) - y0);
        for (int i = 0; i < faces.Length; i += 3)
        {
            Vector2 a = P(faces[i]), b = P(faces[i + 1]), c = P(faces[i + 2]);
            for (int y = (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y)); y <= Math.Min(N - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) + 1); y++)
                for (int x = (int)MathF.Min(a.X, MathF.Min(b.X, c.X)); x <= Math.Min(N - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)) + 1); x++)
                    if (Geometry2D.PointIsInsideTriangle(new Vector2(x, y), a, b, c)) seen[y * N + x] = true;
        }
        return seen;
        Vector2 P(Vector3 v) => new((v.Z - z0) * k, (v.Y - y0) * k);
    }

    /// <summary>The sleeper's own hands: on each gun at every place it is held, close against it and not buried in it.</summary>
    void Hands()
    {
        foreach (WeaponDef def in Guns)
        {
            Vector3[] gun = Faces(GunModel.Build(def).Root);
            MeshInstance3D hands = GunHands.Build(def.Id);
            Vector3[] skin = hands.Mesh.GetFaces();
            hands.Free();
            string apart = "";
            var holds = GunHands.HeldAt(def.Id);
            foreach (var (what, at) in holds)
            {
                // A place held has the gun in it (or a string a finger's breadth off), and hand on both sides of it and before or under it.
                // (A mine lies on the open palm: hand right under it.)
                float thing = Off(gun, at);
                int sides = new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back, Vector3.Down }.Count(w => Meets(skin, at, w) < 0.075f);
                bool held = def.Id == "prox-mine" ? Meets(skin, at, Vector3.Down) < 0.03f : sides >= 3;
                if (thing > 0.03f || !held) apart += Say($" the {what} ({thing * 1000f:F0} mm from the gun, hand on {sides} sides of it)");
            }
            Check(holds.Count > 0 && apart == "", $"the sleeper's hands are on the {def.Id} at every place it is held ({string.Join(", ", holds.Select(h => h.What))}){(apart == "" ? "" : ": not at" + apart)}");
        }
    }

    /// <summary>Where every hand tool has had its grip and its muzzle since before any was drawn, in the hands' rig, m; its front may end this far either side of that muzzle.</summary>
    static readonly Vector3 ToolGrip = new(0.17f, -0.21f, -0.33f), ToolMuzzle = new(0.17f, -0.145f, -0.56f);
    const float ToolEnds = 0.015f;

    /// <summary>The most triangles a drawn tool may have: in the hand before the eye, and in anyone else's or hung up.</summary>
    const int MostTool = 2900, MostToolHung = 1700;

    /// <summary>The five hand tools as the hands hold them: grip and muzzle where they were; and the drawn ones light enough, the sleeper's hand closed on them, their lamps lit together.</summary>
    void Tools()
    {
        foreach (string id in Slice.Items.PlayerInventory.ToolItems.Append(Slice.Items.PlayerInventory.PlatingGun).Append(Slice.Items.PlayerInventory.PaintGun))
        {
            Slice.Items.ItemModel m = HeldTool.Build(GameData.Shared.Items.Item(id));
            Transform3D into = m.Root.Transform;
            Vector3 tip = into * m.Tip.Position;
            int lenses = m.Lenses.Count;
            Vector3[] faces = Faces(m.Root).Select(v => into * v).ToArray();
            float left = Meets(faces, ToolGrip + Vector3.Left * 0.2f, Vector3.Right), right = Meets(faces, ToolGrip + Vector3.Right * 0.2f, Vector3.Left);
            var line = faces.Where(v => new Vector2(v.X - ToolMuzzle.X, v.Y - ToolMuzzle.Y).Length() < 0.05f).ToArray();
            float past = line.Length == 0 ? float.PositiveInfinity : ToolMuzzle.Z - line.Min(v => v.Z);
            Check(tip.DistanceTo(ToolMuzzle) < 0.0005f && MathF.Abs(past) < ToolEnds && left is > 0.17f and < 0.195f && right is > 0.17f and < 0.195f,
                Say($"the {id} has its grip and its muzzle where they were (muzzle {tip.DistanceTo(ToolMuzzle) * 1000f:F2} mm off, its front {past * 1000f:F0} mm past it, the grip {(0.2f - left) * 1000f:F0} and {(0.2f - right) * 1000f:F0} mm to its sides)"));
            if (!ToolDrawings.Has(id)) continue; // (a drill: today's body until its own is picked)
            MeshInstance3D hung = HeldTool.Hung(id), hand = GunHands.Build(id);
            int near = faces.Length / 3, far = hung.Mesh.GetFaces().Length / 3;
            hung.Free();
            Check(near <= MostTool && far <= MostToolHung && far < near, $"the {id} is light enough to draw ({near} triangles in the hand, {far} as others carry it)");
            Vector3 grip = GunHands.HeldAt(id)[0].At;
            Vector3[] skin = hand.Mesh.GetFaces(), own = faces.Select(v => into.AffineInverse() * v).ToArray();
            hand.Free();
            int sides = new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back, Vector3.Down }.Count(w => Meets(skin, grip, w) < 0.075f);
            float off = Off(own, grip);
            Check(m.Drawing == id && lenses == 1 && off < 0.03f && sides >= 3, Say($"the sleeper's hand is on the {id}'s grip ({off * 1000f:F0} mm from it, hand on {sides} sides), and its lamps light together"));
        }
    }

    /// <summary>The people who carry one, any of the 17: many sizes and dress, standing, walking and aiming, each hand closed on the gun itself, where its row of <see cref="GunHolds"/> has it, and behind its muzzle.</summary>
    void Others()
    {
        WorldChoice world = WorldChoice.Tested;
        var dice = Rolls.From(world.Seed);
        var generator = new PeopleGenerator(DataFiles.LoadWildlife().People, new WorldConditions { Seed = world.Seed, Alienness = (float)dice.NextDouble(), TempC = -25f + 65f * (float)dice.NextDouble() });
        foreach (WeaponDef def in Guns)
        {
            string prop = Weapons.PropOf(def.Item);
            GunHold hold = GunHolds.Of(def.Id);
            Vector3[] gun = Faces(GunModel.Build(def, false).Root);
            Vector3 right = GunHands.HeldAt(def.Id)[0].At;
            float worst = 0f, astray = 0f, clear = float.PositiveInfinity;
            string at = "", who = "";
            int carried = 0, aimed = 0;
            for (int n = 0; n < 60 && carried + aimed < 36; n++)
            {
                HumanRig rig = Someone(generator, dice, prop);
                if (rig == null) continue;
                float size = HumanBody.ArmScale(rig.Species.Figure);
                foreach (float aim in new[] { 0f, 1f })
                    foreach (float speed in new[] { 0f, 1.3f })
                    {
                        rig.Drive(new Gesture { Feet = Vector3.Zero, Aim = aim, Speed = speed, Walked = speed * 0.7f, Clock = n * 0.37f });
                        Transform3D into = (rig.Pose[Piece(rig, "prop")] * Clip.InProp(def, rig.Species.Figure)).AffineInverse();
                        for (int side = 0; side < 2; side++)
                        {
                            if ((side == 1 ? rig.GripRightOn : rig.GripLeftOn) < 0.999f || side == 1 && hold.Right == HandWay.String) continue; // (a hand not on it; the string's hand has the string: the rig draws it from there)
                            if (aim > 0f) aimed++; else carried++;
                            Vector3 hand = into * rig.HoldOf(side);
                            float off = Off(gun, hand);
                            if (off > worst) (worst, at) = (off, $"{(side == 1 ? "right" : "left")} hand, {(aim > 0f ? "aiming" : "carried")}, {(speed > 0f ? "walking" : "standing")}, {rig.Species.Figure.Height:F2} m");
                            // Where its row has it: a pistol's second hand has no place of its own, it closes round the first.
                            Vector3 near = new Vector3(0f, hold.Lift, -hold.Near) * GunMesher.Tenth, far = new Vector3(0f, hold.Lift, -hold.Far) * GunMesher.Tenth;
                            if (side == 1 || hold.Left == HandWay.Riser) near = far = side == 1 ? right : GunHands.HeldAt(def.Id)[1].At;
                            float from = side == 1 || hold.Two ? hand.DistanceTo(Geometry3D.GetClosestPointToSegment(hand, near, far)) : 0f;
                            if (from > astray) (astray, who) = (from, $"{(side == 1 ? "right" : "left")} hand, {(aim > 0f ? "aiming" : "carried")}, {(speed > 0f ? "walking" : "standing")}, {rig.Species.Figure.Height:F2} m");
                            clear = MathF.Min(clear, hand.Z - 0.5f * HandMake.Breadth * rig.HandSizeOf(side) / size - Muzzles[def.Id].Z);
                        }
                    }
            }
            // (A holstered pistol is in nobody's hand.)
            bool judged = aimed >= 12 && (carried >= 12 || Weapons.HoldOf(prop) == HoldKind.Pistol);
            string held = string.Join(" and ", GunHands.HeldAt(def.Id).Select(h => h.What));
            Check(judged && worst < 0.03f, Say($"people's hands close on the {def.Id} itself ({carried} hands on it carried, {aimed} aimed, the furthest one's middle {worst * 1000f:F0} mm from it: {at})"));
            Check(judged && astray < 0.03f, Say($"people hold the {def.Id} where its row has it: {held} (a hand's middle {astray * 1000f:F0} mm from there at most: {who})"));
            Check(judged && clear > 0f, Say($"nobody's hand is at or past the muzzle of the {def.Id} (the nearest one's edge {clear * 1000f:F0} mm behind it)"));
        }
        Arrow(generator, dice);
    }

    static int Piece(HumanRig rig, string name) => rig.Layout.Pieces.FindIndex(p => p.Name == name);

    /// <summary>One of the world's people with this in hand; null for a machine or a Husk, who carry nothing.</summary>
    static HumanRig Someone(PeopleGenerator generator, Random dice, string prop)
    {
        Species s = generator.Person((ulong)dice.NextInt64(), PersonRole.Guard, founders: generator.FoundersOf((ulong)dice.NextInt64()));
        if (s.Mechanical || s.Figure.Husk) return null;
        s.Figure.Prop = prop;
        return new HumanRig(s);
    }

    /// <summary>A bow in anyone else's hands: an arrow from the string hand past the riser, along the shot's own line, as long as the string is drawn; none carried, and none once it is loosed.</summary>
    void Arrow(PeopleGenerator generator, Random dice)
    {
        int people = 0, missing = 0, left = 0, late = 0, easing = 0;
        float nock = 0f, line = 0f, beside = 0f, past = float.PositiveInfinity, longest = 0f;
        for (int n = 0; n < 60 && people < 12; n++)
        {
            HumanRig rig = Someone(generator, dice, "bow");
            if (rig == null) continue;
            people++;
            int arrow = Piece(rig, HumanBody.ArrowPiece);
            // (Its own drawn length, from its mesh: a piece folded away is a thousandth of it.)
            Vector3 tip = Vector3.Up * MeshBuilder.For(rig.Layout.Pieces[arrow]).GetAabb().End.Y;
            var blend = new PoseBlend(); // (as a view draws it)
            for (int step = 0; step < 3; step++)
            {
                bool drawn = step == 1;
                rig.Drive(new Gesture { Feet = Vector3.Zero, Aim = step == 0 ? 0f : 1f, Loosed = step == 2, Clock = n * 0.37f });
                // Drawn as a view draws it: half a second at each step, and at the loose another act begins, so the body still eases. What is
                // drawn that tick has no arrow, whatever else of it is on its way.
                double now = 1.0 + step * 0.5;
                Transform3D[] shown = blend.Frame(rig.Pose, Transform3D.Identity, step == 2 ? 1 : 0, 0f, 0.5f, now, rig: rig);
                if (step == 1) shown = blend.Apply(rig.Pose, Transform3D.Identity, now + 0.4);
                bool on = shown[arrow].Basis.Y.Length() > 0.5f;
                if (step == 1 && !on) missing++;
                if (step == 2)
                {
                    if (blend.Active(now)) easing++;
                    if (on) late++;
                }
                Transform3D at = rig.Pose[arrow];
                bool there = at.Basis.Y.Length() > 0.5f;
                if (!drawn) { if (there) left++; continue; }
                if (!there) { missing++; continue; }
                Vector3 way = at.Basis.Y.Normalized(), riser = rig.Pose[Piece(rig, "prop")].Origin - at.Origin;
                nock = MathF.Max(nock, at.Origin.DistanceTo(rig.FistOf(1)));
                line = MathF.Max(line, Mathf.RadToDeg(way.AngleTo(rig.WeaponLine)));
                beside = MathF.Max(beside, (riser - way * riser.Dot(way)).Length());
                float ahead = (at * tip - at.Origin).Dot(way) - riser.Dot(way);
                (past, longest) = (MathF.Min(past, ahead), MathF.Max(longest, ahead));
            }
        }
        Check(people >= 12 && missing == 0 && left == 0, $"people have an arrow on the bow while its string is drawn, and none carried or loosed ({people} archers: {missing} drew with none, {left} times one was left on it)");
        Check(easing >= 12 && late == 0, $"a loosed arrow is off the bow as the body is drawn that same tick, whatever of it still eases ({easing} archers loosed as another act began: {late} still drew one)");
        Check(people >= 12 && missing == 0 && nock < 0.03f && line < HumanRig.OnMark && beside < 0.08f && past > 0.03f && longest < 0.4f, Say($"their arrow goes from the string hand past the riser along the shot's line ({nock * 1000f:F0} mm off the hand, {line:F1} degrees off the line, {beside * 1000f:F0} mm beside the riser, its tip {past * 1000f:F0} to {longest * 1000f:F0} mm past it)"));
    }
}
