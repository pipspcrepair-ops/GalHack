using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Construction;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using N = System.Numerics;
using S = GalHack.Structures;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The plating gun, on a fresh random world, through the game's
/// own keys: a base block on a base, aimed at. A locked plating is refused; the left button sprays
/// iron plates on; a damaged iron block re-plated with hardened plates gives back its iron by its
/// hit-point share, rounded down; a damaged hardened block sprayed again is repaired with plates
/// for the damage; the right button strips it back to its base block for the same refund. Each
/// step changes the block, and the bag, by exactly that.
///
/// Then the paint gun, on that base and on a ship beside it: a block, a device and a deco piece
/// sprayed, copied and bared with the buttons, a coat put together on the tile table, and a
/// hundred sprays that use nothing.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/PlatingTest.tscn
/// </summary>
public partial class PlatingTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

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
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in play.MakeTool()) yield return x;

        S.Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new S.Structure(cat) { Name = "Plating test" };
        S.BlockType bare = cat.Type("base-block"), iron = cat.Type("iron-plated"), hard = cat.Type("hardened-plated");
        s.Set(S.Int3.Zero, S.Building.Make(s, cat.CoreType));
        for (int x = 1; x <= 3; x++) s.Set(new S.Int3(x, 0, 0), S.Building.Make(s, bare));
        s.DirtyChunks.Clear();
        Vector3 site = play.FlatSpot(_game.Start, 30f, span: 8f);
        Vector3 ground = _game.Zone.Grounds.NaturalAt(site.X, site.Z);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * (s.Grid.CellSize * 0.5f + 0.4f)).ToNumerics(), 0f);
        foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        var cell = new S.Int3(2, 0, 0);
        Vector3 face = v.ToWorld(StructureBridge.CellCenter(s, cell) + new N.Vector3(0f, 0f, s.Grid.CellSize * 0.5f));
        _game.Survivor.PlaceOutside((face + new Vector3(0f, -0.4f, 3f)).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in play.PlatingGun()) yield return x;
        Check(_game.Pack.Hand == Slice.Items.HandKind.Plater, "the plating gun in hand");
        var builder = _game.Builder;
        var pack = _game.Pack;
        pack.Add("iron-plate", 10);
        pack.Add("hardened-plate", 10);
        S.Block B() => s.Get(cell);
        float Max() => s.StatsOf(B()).MaxHp;
        int Iron() => pack["iron-plate"];
        int Hard() => pack["hardened-plate"];
        void Hurt(float share) { s.SetHp(cell, Max() * share); v.ApplyEdits(); }

        IEnumerable<int> Pick(S.BlockType plating)
        {
            for (int i = 0; i < builder.Platings.Count && builder.Plating != plating; i++)
            {
                _game.Controls.Wheel = 1;
                yield return 0;
            }
        }
        IEnumerable<int> Aim(bool right = false)
        {
            foreach (int x in _drive.LookAt(face, 6)) yield return x;
            if (right)
            {
                _game.Controls.SecondaryPressed = _game.Controls.Secondary = true;
                yield return 0;
                _game.Controls.Secondary = false;
                yield return 0;
            }
            else foreach (int x in _drive.Click()) yield return x;
            foreach (int x in _drive.Wait(2)) yield return x;
        }

        // Locked: hardened plating is a later unlock.
        foreach (int x in Pick(hard)) yield return x;
        foreach (int x in _drive.LookAt(face, 6)) yield return x;
        Check(builder.Plating == hard && builder.Verdict.Contains("LOCKED"), $"the wheel picks the plating; a locked one says so: \"{builder.Verdict}\"");
        foreach (int x in Aim()) yield return x;
        Check(s.TypeOf(B()) == bare && Hard() == 10, "and a click sprays nothing");

        // Spray: a bare base block takes iron plates.
        foreach (int x in Pick(iron)) yield return x;
        int plates = cat.PlatesOf(S.Building.Make(s, iron));
        foreach (int x in _drive.LookAt(face, 6)) yield return x;
        string said = builder.Verdict;
        foreach (int x in Aim()) yield return x;
        Check(s.TypeOf(B()) == iron && Mathf.IsEqualApprox(B().Hp, Max()) && Iron() == 10 - plates,
            $"sprayed: the base block is iron plated, whole, for {plates} iron plates (bag {Iron()}); the line said \"{said}\"");

        // Re-plate a damaged iron block with hardened: its iron back by its hit-point share, rounded down.
        _game.Progress.AllOpen = true; // the tech opens; the bag still pays
        Hurt(0.6f);
        int refund = (int)MathF.Floor(plates * 0.6f + 1e-4f);
        foreach (int x in Pick(hard)) yield return x;
        foreach (int x in Aim()) yield return x;
        Check(s.TypeOf(B()) == hard && Mathf.IsEqualApprox(B().Hp, Max()) && Hard() == 10 - plates && Iron() == 10 - plates + refund,
            $"re-plated at 60%: hardened, whole, for {plates} hardened plates, {refund} iron back (bag: {Iron()} iron, {Hard()} hardened)");

        // Repair: the same plating on a damaged block tops it up, plates for the damage.
        Hurt(0.3f);
        int cost = (int)MathF.Ceiling(plates * 0.7f - 1e-4f), before = Hard();
        foreach (int x in _drive.LookAt(face, 6)) yield return x;
        said = builder.Verdict;
        foreach (int x in Aim()) yield return x;
        Check(s.TypeOf(B()) == hard && Mathf.IsEqualApprox(B().Hp, Max()) && Hard() == before - cost,
            $"repaired from 30%: whole again for {cost} hardened plates (bag {Hard()}); the line said \"{said}\"");
        foreach (int x in Aim()) yield return x;
        Check(Hard() == before - cost && builder.Verdict.Contains("WHOLE"), $"a whole block takes nothing more: \"{builder.Verdict}\"");

        // Strip: back to the base block, keeping its share; the plates back, rounded down.
        Hurt(0.55f);
        refund = (int)MathF.Floor(plates * 0.55f + 1e-4f);
        before = Hard();
        foreach (int x in Aim(right: true)) yield return x;
        Check(s.TypeOf(B()) == bare && Mathf.IsEqualApprox(B().Hp, Max() * 0.55f) && Hard() == before + refund,
            $"stripped at 55%: a base block at {B().Hp / Max():P0}, {refund} hardened plates back (bag {Hard()})");
        _game.Progress.AllOpen = false;

        foreach (int x in Painting(play, v, site)) yield return x;
    }

    /// <summary>The paint gun on a base and on a ship (owner, 21 Dec: devices and decos take paint "like we would a construction block", with no paint ammo).</summary>
    IEnumerable<int> Painting(Playthrough play, Vessel home, Vector3 site)
    {
        var builder = _game.Builder;
        S.Catalogue cat = _game.Zone.Data.Catalogue;
        var hull = new S.Structure(cat) { Name = "Painted ship" };
        hull.Set(S.Int3.Zero, S.Building.Make(hull, cat.CoreType));
        for (int x = 1; x <= 3; x++) hull.Set(new S.Int3(x, 0, 0), S.Building.Make(hull, cat.Type("iron-plated")));
        hull.DirtyChunks.Clear();
        // (On flat ground of its own: nine metres off the base's, a crystal world's ground stood too steep to stand by it.)
        Vector3 berth = play.FlatSpot(site, 18f, span: 6f);
        Vessel ship = Vessel.Spawn(_game.Zone, hull, (berth + new Vector3(0f, 2f, 0f)).ToNumerics(), 0f, landed: true);
        foreach (int x in _drive.Wait(120)) yield return x;

        foreach (int x in play.PaintGun()) yield return x;
        Check(_game.Pack.Hand == Slice.Items.HandKind.Painter, "the paint gun in hand");

        // A coat put together on the tile table, which stays up between picks.
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        var cut = new List<string>();
        foreach (var page in _game.Menu.Tiles.Pages)
        {
            if (_game.Menu.RectOf($"tile:{page.Tiles[0].Id}") == null || page.Tiles.Any(t => _game.Menu.RectOf($"tile:{t.Id}") is not Rect2 r || r.End.Y > Slice.Ui.Gui.Height)) cut.Add(page.Name);
            foreach (int x in _drive.Tap(Key.N)) yield return x;
            foreach (int x in _drive.Wait(2)) yield return x;
        }
        Check(_game.Menu.Tiles.Pages.Count > 5 && cut.Count == 0, $"every page of paints is on the table whole ({_game.Menu.Tiles.Pages.Count} pages){(cut.Count > 0 ? "; not: " + string.Join(", ", cut) : "")}");
        foreach (var (page, tile) in new[] { ("Colour", "base:0a9396"), ("Second colour", "accent:f4f1e8"), ("Finish", "pattern:Stripes"), ("Finish", "grime:1"), ("Signs 1", "stencil:arrow") })
        {
            foreach (int x in OnPage(tile)) yield return x;
            foreach (int x in _drive.ClickWidget($"tile:{tile}")) yield return x;
        }
        IEnumerable<int> OnPage(string tile)
        {
            for (int i = 0; i < 20 && !_game.Menu.Tiles.Pages[_game.Menu.Tiles.Page].Tiles.Any(t => t.Id == tile); i++)
            {
                foreach (int x in _drive.Tap(Key.N)) yield return x;
                foreach (int x in _drive.Wait(1)) yield return x;
            }
        }
        S.Paint made = S.Paint.Solid(0x0a9396) with { Accent = 0xf4f1e8, Pattern = S.Pattern.Stripes, Grime = 1, Stencil = S.Stencils.Named("arrow") };
        bool up = _game.Menu.Tiles.Visible;
        foreach (int x in _drive.Tap(Key.B)) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(up && !_game.Menu.IsOpen && builder.Coat == made, $"a colour, a second one, a pattern, grime and a sign picked in turn make one coat, and the shape key shuts the table ({S.Paint.Hex(builder.Coat.Base)}: {builder.Coat})");
        foreach (int x in _drive.Tap(Key.R)) yield return x;
        foreach (int x in _drive.Wait(1)) yield return x;
        made = made with { StencilTurn = 1 };
        Check(builder.Coat == made, "the rotate key turns the sign a quarter");

        // A locker kept from before the paint cartridge went still names it: the ship comes back, with the rest of what it held.
        string kept = S.Blueprint.Save(hull) + "block 2 1 0 locker held=paint-cartridge:3,iron-plate:2\n";
        S.Structure old = S.Blueprint.Load(kept, cat, out var errors);
        Vessel back = old == null ? null : Vessel.Spawn(_game.Zone, old, (site + new Vector3(0f, 2f, 9f)).ToNumerics(), 0f, landed: true);
        var hold = back?.Hold(new S.Int3(2, 1, 0))?.Storage;
        Check(hold != null && hold.Count("iron-plate") == 2 && hold.Contents.Ids.Count() == 1, $"a locker kept with paint cartridges in it comes back with the rest ({(hold == null ? string.Join("; ", errors) : _game.Zone.Data.Items.Describe(hold.Contents))})");

        // Every colour has a word: the table's by its own name, any other by the nearest there.
        var nameless = BuildTool.Rack.Where(r => BuildTool.NameOf(r.Colour) != r.Name).Select(r => r.Name).ToList();
        string ink = BuildTool.NameOf(0x101112), steel = BuildTool.NameOf(0x747a82), near = BuildTool.NameOf(0xf09a05);
        Check(nameless.Count == 0 && ink == "Black" && steel == "Grey" && near == "Yellow", $"a colour off the table is named by the table's nearest: 101112 {ink}, 747a82 {steel}, f09a05 {near}{(nameless.Count > 0 ? "; not by their own: " + string.Join(", ", nameless) : "")}");

        foreach (Vessel on in new[] { home, ship })
        {
            S.Structure s = on.Structure;
            string kind = on == home ? "a base" : "a ship";
            Vector3 Face(S.Int3 c) => on.ToWorld(StructureBridge.CellCenter(s, c) + new N.Vector3(0f, 0f, s.Grid.CellSize * 0.5f));
            var block = new S.Int3(2, 0, 0);
            var device = S.Int3.Zero;
            var plan = builder.PlanDeco(on, Slice.Places.Decor.Shared.Catalogue.TryGet("junction-box", out var box) ? box : null, new S.Int3(3, 0, 0), new S.Int3(3, 0, 1), 0);
            DecoPlaced deco = on.AddDeco("junction-box", new S.Int3(3, 0, 1), 0, plan.Cells, plan.Local);
            _game.Survivor.PlaceOutside((Face(block) + new Vector3(0f, 0.3f, 3f)).ToNumerics());
            foreach (int x in _drive.Wait(60)) yield return x;
            Aabb size = deco.Node.MeshInstance.Mesh.GetAabb();
            bool drawn = false;
            var labels = new List<(string Said, bool Clear)>();
            foreach (var (what, at, coat) in new (string, Func<Vector3>, Func<S.Paint?>)[]
            {
                ("a block", () => Face(block), () => S.Building.PaintOf(s, block, S.Dir.PosZ)),
                ("a device", () => Face(device), () => S.Building.PaintOf(s, device, S.Dir.PosZ)),
                ("a deco piece", () => deco.Node.GlobalTransform * new Vector3(size.GetCenter().X, size.GetCenter().Y, size.Position.Z), () => Array.Find(deco.Coats, c => c != null)),
            })
            {
                builder.PickPaint("base:0a9396");
                while (builder.Coat.StencilTurn != 1) builder.TurnStencil();
                foreach (int x in _drive.HoldPrimary(at(), 10, () => coat() == made)) yield return x;
                S.Paint? sprayed = coat();
                if (what == "a deco piece") drawn = DecoPaint.Drawn(deco);
                // Another coat in the gun, then this one taken back off the side with the pick key.
                builder.PickPaint("base:c1121f");
                foreach (int x in _drive.LookAt(at(), 3)) yield return x;
                foreach (int x in _drive.Wait(3)) yield return x;
                var win = new Vector2(1920, 1080);
                Rect2 label = _game.Visor.PromptBox(win, 1f, builder.Verdict);
                labels.Add((builder.Verdict, _game.Visor.NamedBox(win) is Rect2 painted && painted.HasPoint(win / 2f) && !painted.Intersects(label)
                    && label.Position.Y >= 0f && label.End.Y <= Slice.Ui.HudLayout.Compute(win, 1f).Hints.Position.Y));
                foreach (int x in _drive.Tap(Key.Q)) yield return x;
                foreach (int x in _drive.Wait(1)) yield return x;
                S.Paint picked = builder.Coat;
                _game.Controls.SecondaryPressed = _game.Controls.Secondary = true;
                for (int i = 0; i < 60 && (i < 3 || coat() != null); i++) yield return 0; // (the gun works a frame at a time, and a slow frame takes several ticks)
                _game.Controls.Secondary = false;
                foreach (int x in _drive.Wait(1)) yield return x;
                Check(sprayed == made && picked == made && coat() == null,
                    $"{what} on {kind}: the button held sprays the coat on the side aimed at, the tool-mode key takes it into the gun, the other button bares it (sprayed {sprayed}, taken {picked}, then {(coat() is S.Paint left ? $"{left}" : "bare")}; \"{builder.Verdict}\")");
            }

            Check(labels.Count == 3 && labels.All(l => l.Clear && l.Said.Contains("Teal") && l.Said.Contains("in White")),
                $"the paint gun's label on {kind} stands clear of the piece it names, over the key hints, and says its colours in words ({string.Join("; ", labels.Select(l => $"\"{l.Said}\"{(l.Clear ? "" : " NOT CLEAR")}"))})");
            Check(drawn && DecoPaint.Drawn(deco), $"a deco piece on {kind} is drawn in its coat while it has one, and as it is made once bared");

            // A direction board takes a coat to each place on its front: whoever stands before it meets them row by row from the top left, and paints nothing by its rim or its back.
            var catalogue = Slice.Places.Decor.Shared.Catalogue;
            foreach (string id in new[] { "sign-board-short", "sign-board", "sign-board-double" })
            {
                var piece = catalogue.Piece(id);
                var spot = new S.Int3(1, 0, 1);
                var set = builder.PlanDeco(on, piece, new S.Int3(1, 0, 0), spot, 0);
                DecoPlaced board = on.AddDeco(id, spot, 0, set.Cells, set.Local);
                Aabb front = board.Node.MeshInstance.Mesh.GetAabb();
                (float, S.Dir Side)? At(float right, float down, float side) // from its front's top left corner, as it is read
                {
                    Transform3D it = board.Node.Transform;
                    return DecoPaint.Met(board, it * new Vector3(front.End.X - right, front.End.Y - down, side * 0.6f), it.Basis * new Vector3(0f, 0f, -side));
                }
                var met = new List<string>();
                bool right = true;
                for (int j = 0; j < piece.Places.Down; j++)
                    for (int i = 0; i < piece.Places.Across; i++)
                    {
                        var got = At(0.03f + (i + 0.5f) * 0.22f, 0.03f + (j + 0.5f) * 0.23f, -1f);
                        met.Add(got == null ? "none" : $"{(int)got.Value.Side}");
                        right &= got != null && (int)got.Value.Side == j * piece.Places.Across + i;
                    }
                bool rim = At(0.015f, 0.1f, -1f) != null, rear = At(0.2f, 0.1f, 1f) != null;
                Check(right && !rim && !rear && met.Count is 2 or 3 or 6, $"a direction board on {kind} is painted place by place, left to right and down, and not by its rim or its back ({id}: met {string.Join(" ", met)}, rim {rim}, back {rear})");
                on.RemoveDeco(board);
            }
            bool open = _game.Progress.AllOpen;
            _game.Progress.AllOpen = true;
            Check(catalogue.Piece("sign-plate").Listed && _game.Builder.DecoChoices().Any(c => c.Id == "sign-plate") && new[] { "sign-board-short", "sign-board", "sign-board-double" }.All(b => _game.Builder.DecoChoices().Any(c => c.Id == b)), $"building on {kind} offers the sign plate and all three direction boards");
            var goods = _game.Zone.Data.Items;
            var unlisted = catalogue.Pieces.Where(p => !p.Listed).Select(p => p.Id).ToList();
            var sold = unlisted.Where(id => _game.Progress.Node(id) != null || goods.Has(id) || goods.BlockItem(id) != null).ToList();
            var lost = catalogue.Pieces.Where(p => p.Listed && (goods.BlockItem(p.Id) == null || _game.Progress.Node(p.Id) == null)).Select(p => p.Id).ToList();
            Check(sold.Count == 0 && lost.Count == 0, $"every piece the gallery offers on {kind} has a node in the tech tree and an item to make, and none kept off it has either ({unlisted.Count} kept off; offered all the same: {(sold.Count == 0 ? "none" : string.Join(", ", sold))}; missing: {(lost.Count == 0 ? "none" : string.Join(", ", lost.Take(5)))})");
            _game.Progress.AllOpen = open;

            // What is about to be placed there, a block and a deco piece: its label keeps off its ghost just the same.
            builder.DecoTheme = null;
            builder.DecoPieceId = "sign-board";
            var ghosts = new List<(string Said, bool Clear)>();
            foreach (string held in new[] { play.BlockItem("base-block"), GalHack.Items.DecoCatalogue.UniversalItem })
            {
                if (!_game.Pack.Has(held)) _game.Pack.Add(held, 4);
                foreach (int x in CoreScanStage.Hold(play, held, _ => { })) yield return x;
                foreach (int x in _drive.LookAt(Face(block), 12)) yield return x;
                foreach (int x in _drive.Wait(12)) yield return x;
                var win = new Vector2(1920, 1080);
                Rect2 label = _game.Visor.PromptBox(win, 1f, builder.Verdict);
                ghosts.Add((builder.Verdict, _game.Visor.NamedBox(win) is Rect2 ghost && ghost.HasPoint(win / 2f) && !ghost.Intersects(label)
                    && label.Position.Y >= 0f && label.End.Y <= Slice.Ui.HudLayout.Compute(win, 1f).Hints.Position.Y));
            }
            Check(ghosts.Count == 2 && ghosts.All(g => g.Clear && g.Said != ""),
                $"the build tool's label on {kind} stands clear of the ghost of what is about to be placed, over the key hints ({string.Join("; ", ghosts.Select(g => $"\"{g.Said}\"{(g.Clear ? "" : " NOT CLEAR")}"))})");
            foreach (int x in play.PaintGun()) yield return x;

            // A hundred sprays, each a change, with no paint anywhere: the bag is as it was.
            var items = _game.Zone.Data.Items.Items;
            int Held() => items.Sum(i => _game.Pack[i.Id]);
            int bag = Held(), sprays = 0;
            for (int i = 0; i < 100; i++)
            {
                builder.PickPaint(i % 2 == 0 ? "base:c1121f" : "base:f4a100");
                S.Paint? was = S.Building.PaintOf(s, block, S.Dir.PosZ);
                foreach (int x in _drive.HoldPrimary(Face(block), 4, () => S.Building.PaintOf(s, block, S.Dir.PosZ) != was)) yield return x;
                if (S.Building.PaintOf(s, block, S.Dir.PosZ) == builder.Coat) sprays++;
            }
            Check(sprays == 100 && Held() == bag && !_game.Zone.Data.Items.Has("paint-cartridge"), $"a hundred sprays on {kind} use nothing ({sprays} took; the bag holds {Held()} things, {bag} before)");
        }
    }
}
