using System;
using System.Collections.Generic;
using System.Numerics;
using GalHack.Deco;
using TerrainDigging.Terrain;
using Planets.Gen;
using Planets.Look;
using PlanetSurface.World;
using GTerrain = GalHack.Terrain;

namespace PlanetSurface.Infra;

public partial class InfraLayer
{
    /// <summary>Whether a deposit's surface tell is solid. The slice turns this off: its rocks would stop the tool's ray short of the ore under them.</summary>
    public static bool OreTellsCollide = true;

    /// <summary>
    /// The ground's tells of the ore under it (design doc "Deposit shapes"): every deposit of the
    /// planet shows itself in the rock over it, the way a prospector reads ground. A deposit that
    /// breaks the surface stands as an outcrop (slabs, a bedrock knuckle or a boulder cluster with
    /// the ore's colour in its veins), a shallow one as scree, a deep one as a fracture. Their veins
    /// are matte, never neon: the ore reads by its rock and texture first, its colour second. Few of
    /// them lie out in open country, where a rock stands out; rock country shows more. None on a
    /// place's pad, a road or in water. The rest show only in the ground's speckle and on the scanner.
    /// </summary>
    public static IEnumerable<Piece> OrePieces(PlanetWorld world)
    {
        foreach (Deposit d in world.Map.Deposits.InRect(0, 0, world.Width, world.Height))
            if (HasTell(world, d)) yield return new OreTellPiece { Deposit = d, X = Mathx.WrapX(d.X, world.Width), Z = Mathx.Wrap(d.Y, world.Height) };
    }

    /// <summary>How many deposits show a rock at the surface out in open country, and in rock country (deposits are few and big: most show).</summary>
    public const float OpenShare = 0.3f, RockyShare = 0.6f;

    /// <summary>Whether a deposit shows itself at the surface at all.</summary>
    public static bool HasTell(PlanetWorld world, Deposit d)
    {
        double x = Mathx.WrapX(d.X, world.Width), z = Mathx.Wrap(d.Y, world.Height);
        if (world.Source.StampWeight(x, z) > 0f || world.Source.Reserved(x, z, GTerrain.PlanetTerrainSource.OreRadius(d) * 1.05f) || world.Source.WaterSurfaceAt(x, z, out _)) return false;
        Biome biome = world.Palette.BiomeAt(x, z);
        bool rocky = biome is Biome.Cliff or Biome.RedRock or Biome.Badlands or Biome.MesaTop or Biome.Basalt or Biome.Obsidian or Biome.Tundra or Biome.IceTundra;
        return Hash.Unit(Hash.Of((ulong)(long)(d.X * 10), (long)(d.Y * 10), (long)d.Kind, 0x7E11)) < (rocky ? RockyShare : OpenShare);
    }

    /// <summary>A tell's id among <see cref="PlanetWorld.Felled"/> (negative, so it never meets a tree's): broken tells stay gone, as felled trees do.</summary>
    public static long TellId(Deposit d) => long.MinValue | (long)(Hash.Of((ulong)(long)(d.X * 10), (long)(d.Y * 10), (long)d.Kind) >> 2);

    /// <summary>A tell rock is broken (<see cref="Break"/>).</summary>
    public void BreakTell(Deposit d) => Break(TellId(d), d.X, d.Y);

    /// <summary>
    /// A breakable piece is taken away for good (a tell rock broken, the world's dressing whose ground went): its collider goes on this tick
    /// (<see cref="TakeApart"/>). The tile's breakables are drawn as one mesh, so they are built again without it, on a worker, and
    /// swapped in the moment that's done. False if it was gone already.
    /// </summary>
    bool Break(long id, double x, double z)
    {
        if (_world == null || !_world.Felled.Add(id)) return false;
        TakeApart(id);
        long key = Key((int)(Mathx.WrapX(x, _world.Width) / TileSize), (int)(Mathx.Wrap(z, _world.Height) / TileSize));
        if (_tiles.TryGetValue(key, out Tile tile)) tile.BreakablesStale = true;
        return true;
    }

    /// <summary>
    /// The ground was dug away (any edit: the tool, a blast, a lift-off's cut): a tell over it, and the world's dressing standing on it,
    /// have nothing holding them up, so they go too. Each piece of dressing that goes is said by <see cref="Broke"/> (its foot, the world's frame).
    /// </summary>
    public void GroundDug(IReadOnlyList<RemovedCell> cells)
    {
        if (_world == null || cells.Count == 0) return;
        double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue;
        foreach (RemovedCell c in cells)
        {
            x0 = Math.Min(x0, c.Cell.X);
            x1 = Math.Max(x1, c.Cell.X + 1);
            z0 = Math.Min(z0, c.Cell.Z);
            z1 = Math.Max(z1, c.Cell.Z + 1);
        }
        const double Reach = 4;
        double wx = Mathx.WrapX(x0 - Reach, _world.Width), wz = Mathx.Wrap(z0 - Reach, _world.Height);
        foreach (Deposit d in _world.Map.Deposits.InRect(wx, wz, wx + x1 - x0 + 2 * Reach, wz + z1 - z0 + 2 * Reach))
        {
            if (_world.Felled.Contains(TellId(d))) continue;
            float radius = GTerrain.PlanetTerrainSource.OreRadius(d) * 0.6f, ground = _world.Terrain.Natural(d.X, d.Y);
            foreach (RemovedCell c in cells)
            {
                double dx = Mathx.WrapDelta(c.Cell.X + 0.5 - d.X, _world.Width), dz = Mathx.WrapDelta(c.Cell.Z + 0.5 - d.Y, _world.Height);
                if (dx * dx + dz * dz > radius * radius || c.Cell.Y < ground - 1.5f) continue;
                BreakTell(d);
                break;
            }
        }
        DressDug(cells, x0, x1, z0, z1);
    }

    /// <summary>The tile's tells as they stand, on their own builder (nothing if none are left).</summary>
    TileBuilder BreakablesOf(Tile tile, List<Piece> pieces)
    {
        var b = new TileBuilder(_world, tile.Ix * TileSize, tile.Iz * TileSize);
        foreach (Piece p in pieces)
            if (p is BreakablePiece t) t.Into(b);
        return b.Cut();
    }

    /// <summary>The kind of tell a deposit shows, by how deep it lies.</summary>
    public static DecoTellKind TellOf(Deposit d) => d.Depth <= 0.01f ? DecoTellKind.Outcrop : d.Depth < 3f ? DecoTellKind.Scree : DecoTellKind.Fracture;

    sealed class OreTellPiece : BreakablePiece
    {
        public Deposit Deposit;

        public override void Into(TileBuilder b)
        {
            Deposit d = Deposit;
            if (b.World.Felled.Contains(TellId(d))) return;
            // The world's own rock, with a little of the ground it lies in: the ore shows in its veins, in its own colour on every
            // world, the rock giving way where it would hide them (DepositLook.Around).
            PlanetWorld world = b.World;
            Rgb ore = DepositLook.Color(d.Kind), land = world.Palette.SoilAt(Mathx.WrapX(d.X, world.Width), Mathx.Wrap(d.Y, world.Height), out _);
            Rgb rock = DepositLook.Around(Rgb.Lerp(world.Palette.Rock, land, 0.12f), d.Kind);
            bool glints = d.Kind is DepositKind.Iron or DepositKind.Copper or DepositKind.Magnesium or DepositKind.Cobalt or DepositKind.Neodymium or DepositKind.Gold or DepositKind.Gravium or DepositKind.Crystal or DepositKind.Silicon or DepositKind.Starsilver;
            ulong seed = Hash.Of((ulong)(long)(d.X * 10), (long)(d.Y * 10), (long)d.Kind);
            float radius = GTerrain.PlanetTerrainSource.OreRadius(d) * (TellOf(d) == DecoTellKind.Fracture ? 0.5f : 0.7f);
            // Stunted growth on scree only where the biome grows anything low, in its own colour.
            DecoRgb? growth = null;
            if (world.Flora.LowGrowth(world.Palette.BiomeAt(Mathx.WrapX(d.X, world.Width), Mathx.Wrap(d.Y, world.Height))) is Rgb low)
            {
                Rgb c = low.Saturate(0.8f);
                growth = new DecoRgb(c.R, c.G, c.B);
            }
            // A big body shows over much of its ground: its main tell over the middle, and lesser ones round
            // it out to the body's edge (a cluster of slabs, knuckles or scree, not one small rock).
            float body = GTerrain.PlanetTerrainSource.OreRadius(d);
            int count = Math.Clamp(1 + (int)((body - 2.5f) / 1.2f), 1, 4);
            for (int k = 0; k < count; k++)
            {
                float a = (seed % 628) / 100f + k * MathF.Tau / Math.Max(1, count - 1), off = k == 0 ? 0f : body * 0.65f;
                double tx = d.X + MathF.Cos(a) * off, tz = d.Y + MathF.Sin(a) * off;
                float r = k == 0 ? radius : radius * 0.55f;
                ulong each = Hash.Of(seed, k, 0x7E1);
                DecoMeshData mesh = DecoOreTells.Build(TellOf(d), new DecoRgb(ore.R, ore.G, ore.B), DepositLook.Glow(d.Kind) * 0.3f, glints, each, r, new DecoRgb(rock.R, rock.G, rock.B), growth: growth);
                // Laid along the slope and sunk in by whatever the ground still falls away under its rim.
                Matrix4x4 place = Matrix4x4.CreateRotationY((each % 360) * MathF.PI / 180f) * b.Seat(tx, tz, r);
                // A rock's edge can reach a place's pad, where nothing solid may stand in a way in: there it stays scenery.
                bool clear = true;
                for (int q = 0; q < 8 && clear; q++)
                    clear = b.World.Source.StampWeight(Mathx.WrapX(tx + MathF.Cos(q * MathF.PI / 4f) * (r + 2f), b.World.Width), Mathx.Wrap(tz + MathF.Sin(q * MathF.PI / 4f) * (r + 2f), b.World.Height)) <= 0f;
                if (k > 0 && (b.World.Source.WaterSurfaceAt(Mathx.WrapX(tx, b.World.Width), Mathx.Wrap(tz, b.World.Height), out _) || b.World.Source.StampWeight(Mathx.WrapX(tx, b.World.Width), Mathx.Wrap(tz, b.World.Height)) > 0f)) continue;
                b.Part = TellId(d); // broken, its rocks' collision goes with it
                b.Merge(mesh, place, collide: OreTellsCollide && clear);
                b.Part = 0;
            }
        }
    }
}

public sealed partial class TileBuilder
{
    /// <summary>
    /// The transform that seats something <paramref name="radius"/> round on the ground at a point: tilted
    /// with the slope (<paramref name="steepest"/> rise per metre at most), and down by the most the ground
    /// falls short of its base anywhere round its rim, so no edge hangs over the ground.
    /// </summary>
    public Matrix4x4 Seat(double x, double z, float radius, float steepest = 0.6f)
    {
        Vector3 Up(double px, double pz, out float y, out float sx, out float sz)
        {
            y = Ground(px, pz);
            sx = (Ground(px + radius, pz) - Ground(px - radius, pz)) / (2f * radius);
            sz = (Ground(px, pz + radius) - Ground(px, pz - radius)) / (2f * radius);
            float slope = MathF.Sqrt(sx * sx + sz * sz);
            if (slope > steepest)
            {
                sx *= steepest / slope;
                sz *= steepest / slope;
            }
            return Vector3.Normalize(new Vector3(-sx, 1f, -sz));
        }
        Vector3 n = Up(x, z, out float y, out float gx, out float gz);
        float low = 0f;
        for (int k = 0; k < 24; k++)
        {
            // The rim and a little past it: the slope carries a tilted rim out over the ground beyond it.
            float a = k * MathF.PI / 12f, r = radius * (k % 2 == 0 ? 0.8f : 1.2f), dx = MathF.Cos(a) * r, dz = MathF.Sin(a) * r;
            low = MathF.Min(low, Ground(x + dx, z + dz) - (y + gx * dx + gz * dz));
        }
        Vector3 axis = Vector3.Cross(Vector3.UnitY, n);
        Matrix4x4 tilt = axis.LengthSquared() < 1e-8f ? Matrix4x4.Identity : Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(n.Y, -1f, 1f)));
        Vector3 at = Local(x, y + low - 0.05f, z);
        // The rim as it ends up, tilted: down by whatever of it still stands over the ground.
        float over = 0f;
        for (int k = 0; k < 24; k++)
        {
            float a = k * MathF.PI / 12f;
            Vector3 rim = Vector3.TransformNormal(new Vector3(MathF.Cos(a) * radius, 0f, MathF.Sin(a) * radius), tilt) + at;
            over = MathF.Max(over, rim.Y - Ground(OriginX + rim.X, OriginZ + rim.Z));
        }
        return tilt * Matrix4x4.CreateTranslation(at - Vector3.UnitY * over);
    }

    /// <summary>Copies a deco mesh into the tile under a transform; its collision boxes become collision.</summary>
    public void Merge(DecoMeshData data, Matrix4x4 place, bool collide)
    {
        for (int s = 0; s < data.Surfaces.Length; s++)
        {
            DecoSurfaceData src = data.Surfaces[s], dst = Mesh.Surfaces[s];
            for (int i = 0; i < src.Positions.Count; i++)
            {
                dst.Positions.Add(Vector3.Transform(src.Positions[i], place));
                dst.Normals.Add(Vector3.Normalize(Vector3.TransformNormal(src.Normals[i], place)));
                dst.Colors.Add(src.Colors[i]);
            }
        }
        Mesh.Min = Vector3.Min(Mesh.Min, Vector3.Transform(data.Min, place));
        Mesh.Max = Vector3.Max(Mesh.Max, Vector3.Transform(data.Max, place));
        if (!collide) return;
        foreach (DecoBox box in data.Boxes)
        {
            Vector3 c = Vector3.Transform(box.Centre, place);
            Vector3 ax = Vector3.TransformNormal(box.X * box.Half.X, place), ay = Vector3.TransformNormal(box.Y * box.Half.Y, place), az = Vector3.TransformNormal(box.Z * box.Half.Z, place);
            CollisionBox(c, ax, ay, az);
        }
    }
}
