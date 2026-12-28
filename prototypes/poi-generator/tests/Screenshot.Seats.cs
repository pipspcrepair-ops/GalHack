using System.Collections.Generic;
using System.Linq;
using Godot;
using PoiGenerator.Gen;
using GalHack.Testing;

namespace PoiGenerator;

/// <summary>
/// seats:&lt;sheet&gt;:&lt;sheets&gt; lays out one fresh place in use of every family with a console, a locker or a bed among its own blocks, and shows one of
/// each left once its rooms are dressed from in front and a little to the side at eye height, the wall it stands to behind it: one tile a family and kind on a sheet (--out), and each by itself beside it. --seed=N replays it.
/// </summary>
public partial class Screenshot
{
    async void SeatShots(string view, string sheetPath)
    {
        string[] a = view.Split(':');
        int sheet = int.Parse(a[1]), sheets = int.Parse(a[2]);
        var lib = _main.Library;
        var tiles = new List<(Image Img, string Label)>();
        _main.Camera.AddChild(new OmniLight3D { LightColor = new Color("fff0dc"), LightEnergy = 0.9f, OmniRange = 14f, OmniAttenuation = 1.1f, ShadowEnabled = false });
        List<FamilyDef> all = lib.Laid.OrderBy(f => f.Id, System.StringComparer.Ordinal).ToList();
        for (int n = all.Count * (sheet - 1) / sheets; n < all.Count * sheet / sheets; n++)
        {
            FamilyDef f = all[n];
            var rng = new Rng(_seed + (ulong)n);
            if (PoiFactory.TryLayout(lib, f, 0, f.Rarity, rng.Next(), null, out _) is not { } layout) continue;
            PoiInstance poi = PoiFactory.Spawn(lib, layout, PoiState.Active, rng.Next());
            BlockGrid g = poi.Blocks;
            BlockType[] kinds = { BlockType.Terminal, BlockType.Locker, BlockType.Bed };
            if (!g.Blocks().Any(x => kinds.Contains(x.Block.Type))) continue;
            // (dressed first: a dressed room's own pieces stand in place of the plan's, and what is left is looked at)
            _main.Show(poi);
            _main.HideHud(true);
            _main.Player.Lamp.Visible = false;
            await Frames(20);
            foreach (BlockType kind in kinds)
            {
                // From as far in front of it as the room is clear, at most 2.6 m.
                var spot = g.Blocks().Where(x => x.Block.Type == kind && x.Block.Facing.IsHorizontal())
                    .SelectMany(x => (kind == BlockType.Bed ? Dirs.Horizontal : new[] { x.Block.Facing }).Select(d => (x.Cell, Way: d, Clear: Enumerable.Range(1, 3).TakeWhile(k => Open(x.Cell + d.Vec() * k)).Count())))
                    .OrderByDescending(s => s.Clear).Select(s => ((Int3, Dir, int)?)s).FirstOrDefault();
                if (spot is not var (at, way, clear) || clear == 0) continue;
                Vector3 mid = new(at.X + 0.5f, at.Y + 0.8f, at.Z + 0.5f), to = new(way.Vec().X, 0, way.Vec().Z), side = new(-to.Z, 0, to.X);
                Vector3 eye = mid + to * (clear - 0.1f) + side * 0.4f + Vector3.Up * (EyeHeight - 0.8f);
                _main.Camera.GlobalTransform = new Transform3D(Basis.Identity, _main.Stage.ToGlobal(eye)).LookingAt(_main.Stage.ToGlobal(mid), Vector3.Up);
                _main.Camera.Fov = 75f;
                _main.FreezeCamera = true;
                await Frames(15);
                string what = $"{f.Name}: {(kind == BlockType.Terminal ? "console" : kind == BlockType.Locker ? "locker" : "bed")}";
                Image img = await Grab();
                img.SavePng($"{sheetPath.GetBaseName()}-{tiles.Count:00}-{f.Id}-{kind}.png");
                tiles.Add((img, what));
            }
            bool Open(Int3 c) => g.InBounds(c) && !BlockInfo.Collides(g.Get(c).Type) && !BlockInfo.Collides(g.Get(c + Int3.Up).Type);
        }
        GD.Print($"seats: {tiles.Count} tiles, seed {_seed}");
        Sheet(tiles, $"What stands to a wall, a place of each kind ({sheet} of {sheets}), seed {_seed}");
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, "frame_post_draw");
        Error result = GetViewport().GetTexture().GetImage().SavePng(sheetPath);
        GD.Print(result == Error.Ok ? $"saved {sheetPath}" : $"could not save {sheetPath}: {result}");
        Backstop.Quit(this, result == Error.Ok ? 0 : 1);
    }
}
