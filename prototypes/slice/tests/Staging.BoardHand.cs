using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Vessels;
using DecoPiece = GalHack.Items.DecoPiece;
using Structure = GalHack.Structures.Structure;
using N = System.Numerics;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

public sealed partial class Staging
{
    /// <summary>A direction board put up by a sleeper's own hand with a deco block, then painted place by place with the paint gun, seen through the sleeper's eyes. --dir=DIR</summary>
    IEnumerable<int> BoardByHandView()
    {
        string dir = _args.GetValueOrDefault("dir", "board");
        System.IO.Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
        // The hour the sun shines fullest on the wall's front, some way up.
        float Lit(double hour) { Vector3 sun = _game.Zone.Sky.SunAt(hour); return sun.Y > 0.35f ? sun.Z : -2f; }
        Harness.TimeOfDay(_game.Zone, Enumerable.Range(0, 96).Select(i => i / 96.0).MaxBy(Lit));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        foreach (int x in _drive.Wait(2)) yield return x;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Wall", Mode = CoreMode.Base };
        for (int x = -4; x <= 4; x++) for (int y = 0; y <= 3; y++) s.Set(new Int3(x, y, 0), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(0, 0, -1), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vector3 ground = Play.FlatSpot(_game.Start, 30f, span: 8f);
        Vessel wall = Vessel.SpawnBase(_game.Zone, s, (ground + Vector3.Up * 0.4f).ToNumerics(), 0f);
        _game.Survivor.PlaceOutside((ground + new Vector3(0f, 0.3f, 2.4f)).ToNumerics());
        foreach (int x in _drive.UntilSettled(60)) yield return x;

        _game.Progress.AllOpen = true;
        Hand((GalHack.Items.DecoCatalogue.UniversalItem, 4));
        foreach (int x in Play.ToToolbar(GalHack.Items.DecoCatalogue.UniversalItem, 1)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        foreach (string kind in new[] { "sign-board", "sign-board-double" })
        {
            _game.Survivor.PlaceOutside((ground + new Vector3(0f, 0.3f, 2.4f)).ToNumerics());
            foreach (int x in _drive.UntilSettled(60)) yield return x;
            // The piece chosen in the gallery and clicked on to the wall at eye height.
            _game.Builder.DecoTheme = null;
            _game.Builder.DecoPieceId = kind;
            _game.Builder.DecoYaw = 0;
            foreach (int x in Play.Select(1)) yield return x;
            var on = new Int3(0, 1, 0);
            foreach (int x in _drive.LookAt(wall.ToWorld(new N.Vector3(0f, 1f, 0.5f)), 12)) yield return x;
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in Shot($"{dir}/{kind}-1-choosing.png")) yield return x;
            int before = _game.Pack[GalHack.Items.DecoCatalogue.UniversalItem];
            foreach (int x in Play.PlaceBlock(1, wall, on, Dir.PosZ)) yield return x;
            DecoPlaced board = wall.Decos.LastOrDefault() ?? throw new InvalidOperationException("SET-UP MISS: the board didn't go up");
            GD.Print($"BOARD {board.Piece} up; deco blocks {before} to {_game.Pack[GalHack.Items.DecoCatalogue.UniversalItem]}");
            foreach (int x in Play.PaintGun()) yield return x; // (the deco block put away: its ghost would stand over the board)
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in Shot($"{dir}/{kind}-2-up.png")) yield return x;

            // An arrow and two signs, each a coat from the gun's own tiles.
            Aabb front = board.Node.MeshInstance.Mesh.GetAabb();
            DecoPiece piece = Slice.Places.Decor.Shared.Catalogue.Piece(board.Piece);
            var coats = new[] { ("1d5fa8", "arrow", 2), ("0a9396", "medical", 0), ("f4a100", "generator", 0) };
            for (int n = 0; n < coats.Length; n++)
            {
                var (colour, sign, turn) = coats[n];
                _game.Builder.PickPaint("accent:101112");
                _game.Builder.PickPaint($"base:{colour}");
                _game.Builder.PickPaint($"stencil:{sign}");
                while (_game.Builder.Coat.StencilTurn != turn) _game.Builder.TurnStencil();
                int across = n % piece.Places.Across, down = n / piece.Places.Across, at = n;
                Vector3 place = board.Node.GlobalTransform * new Vector3(front.End.X - 0.03f - (across + 0.5f) * 0.22f, front.End.Y - 0.03f - (down + 0.5f) * 0.23f, front.Position.Z);
                foreach (int x in _drive.HoldPrimary(place, 20, () => board.Coats[at] == _game.Builder.Coat)) yield return x;
                GD.Print($"BOARD place {at} {(board.Coats[at] == _game.Builder.Coat ? "painted" : "NOT painted")} {sign}");
            }
            foreach (int x in _drive.Wait(40)) yield return x;
            foreach (int x in Shot($"{dir}/{kind}-3-painted.png")) yield return x;
            foreach (int x in _drive.WalkTo(wall.ToWorld(new N.Vector3(0f, 0f, 1.5f)), 0.3f, 6f)) yield return x;
            foreach (int x in _drive.LookAt(wall.ToWorld(new N.Vector3(0f, 1f, 0.5f)), 12)) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
            foreach (int x in Shot($"{dir}/{kind}-4-near.png")) yield return x;
            wall.RemoveDeco(board);
        }

        // A plain block of the wall, then the ground: one that has a coat, one with nothing to paint.
        foreach (int x in _drive.LookAt(wall.ToWorld(new N.Vector3(-1f, 1f, 0.5f)), 12)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in Shot($"{dir}/block-near.png")) yield return x;
    }
}
