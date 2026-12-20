using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Items;
using Godot;
using PlanetSurface.World;
using PoiGenerator.Gen;
using NV = System.Numerics.Vector3;

namespace PlanetSurface.Infra;

/// <summary>
/// The decorations library for the world round the places and the alien places' far dressing: one a world
/// (<see cref="PlanetWorld.Deco"/>), made on first need, shared by its tiles; its caches (the looks it has made and their meshes) go with the world (T1.8: a static one grew by every
/// world's looks). Planning a site is not thread-safe in the library, so tiles take turns.
/// </summary>
public sealed class InfraDeco
{
    readonly object _gate = new();
    volatile DecoPoi _poi;
    DecoMeshCache _meshes;

    /// <summary>What ships, read once for the game: no world changes it.</summary>
    static readonly Lazy<(DecoCatalogue Catalogue, DecoArrangements Arrangements)> Shipped = new(() =>
    {
        var catalogue = DecoCatalogue.LoadDirectory(ItemsData);
        return (catalogue, DecoArrangements.LoadDirectory(ItemsData, catalogue));
    });

    static string ItemsData => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "shared", "Items", "data"));

    /// <summary>The library's site planner. It is shipped data: one that can't be read throws.</summary>
    public DecoPoi Poi
    {
        get
        {
            if (_poi is { } made) return made; // (no wait for a tile that is planning a site)
            lock (_gate) return _poi ??= new DecoPoi(new DecoForge(Shipped.Value.Catalogue), Shipped.Value.Arrangements);
        }
    }

    /// <summary>Godot meshes for the library's looks (main thread only).</summary>
    public DecoMeshCache Meshes => _meshes ??= new DecoMeshCache(Poi.Forge);

    /// <summary>A site of the library dressed (an evacuation jam, a derailed train...), one tile at a time.</summary>
    public DecoPlan DressSite(string site, ulong seed, TechLevel tech, string state = "abandoned")
    {
        DecoPoi poi = Poi;
        lock (_gate)
        {
            DecoRoom room = poi.SiteRoom(site, seed, (DecoTech)(int)tech, state);
            return poi.DressSite(room);
        }
    }
}

public partial class InfraLayer
{
    /// <summary>A vehicle of a wreck site's id among <see cref="PlanetWorld.Felled"/>: one taken apart stays gone, as felled trees do.</summary>
    public static long WreckId(WreckSite site, int index) => long.MinValue | (long)(Hash.Of(site.Seed, index, 0x3EC5) >> 2);

    /// <summary>A site of abandoned vehicles, dressed by the library and set on the ground piece by piece, its lane down the road. Each vehicle is solid on the world's ticks, a body of its own (InfraLayer.Solids.cs).</summary>
    sealed class WreckPiece : Piece
    {
        public WreckSite Site;

        public override void Emit(TileBuilder b)
        {
            InfraDeco deco = b.World.Deco;
            DecoPlan plan = deco.DressSite(Site.Site, Site.Seed, Site.Tech);
            if (plan == null) return;
            // Each piece seats on the ground under it (a pile-up keeps its stacking; a train's cars stay on their line).
            var seats = plan.Placements.Select(pl =>
            {
                var (x, z) = Site.World(pl.X, pl.Z);
                if (pl.Assembly >= 0 || pl.Support >= 0) return (Local: b.Local(x, b.Ground(x, z), z), Tilt: System.Numerics.Matrix4x4.Identity);
                GalHack.Deco.DecoRect foot = GalHack.Deco.DecoLayout.Footprint(deco.Poi.Forge, pl);
                float reach = MathF.Max(0.6f, MathF.Min(foot.U.Length(), foot.V.Length()));
                System.Numerics.Matrix4x4 seat = b.Seat(x, z, reach, 0.3f);
                return (Local: seat.Translation, Tilt: seat with { Translation = NV.Zero });
            }).ToArray();
            NV corner = b.Local(Site.X, Site.Y, Site.Z);
            PlanetWorld world = b.World;
            float yaw = Mathf.DegToRad(Site.Yaw), siteY = Site.Y;
            Basis toSite = new Basis(Vector3.Up, yaw).Inverse();
            var siteAt = new Transform3D(new Basis(Vector3.Up, yaw), new Vector3(corner.X, siteY, corner.Z));
            // Where each piece stands in the site, on the ground under it and tilted with its slope: drawn there, and solid there.
            var placed = new Transform3D[plan.Placements.Count];
            for (int p = 0; p < placed.Length; p++)
            {
                DecoPlacement pl = plan.Placements[p];
                var (local, t) = seats[p];
                // The slope, in the site's frame, under the piece's own turn.
                var slope = new Basis(new Vector3(t.M11, t.M12, t.M13), new Vector3(t.M21, t.M22, t.M23), new Vector3(t.M31, t.M32, t.M33));
                placed[p] = new Transform3D(toSite * slope * toSite.Inverse() * new Basis(Vector3.Up, Mathf.DegToRad(pl.Yaw)), new Vector3(pl.X, local.Y - siteY + pl.Y, pl.Z));
                b.Wrecks.Add((WreckId(Site, p), Site, p, pl.Look, deco.Poi.Forge.Mesh(pl.Look), siteAt * placed[p])); // its collision boxes forged here, on the worker
            }
            // A piece a step: a jam of vehicles made in one go stopped a frame for 100 ms.
            DecoPlanView view = null;
            b.Extra.Add(() =>
            {
                view = DecoPlanView.Start(plan);
                view.Name = Site.Site;
                view.Position = new Vector3(corner.X, siteY, corner.Z);
                view.Rotation = new Vector3(0, yaw, 0);
                return view;
            });
            for (int p = 0; p < plan.Placements.Count; p++)
            {
                int i = p;
                b.Extra.Add(() =>
                {
                    if (view == null) return null;
                    DecoNode node = view.Add(deco.Meshes, plan.Placements[i], collide: false, lights: false);
                    node.Transform = placed[i];
                    if (world.Felled.Contains(WreckId(Site, i))) node.Visible = false; // taken apart: it goes in the next step
                    return null;
                });
            }
            b.Extra.Add(() =>
            {
                if (view == null) return null;
                view.AddWires(deco.Meshes);
                view.SetMeta("wreck", world.Infra.Wrecks.IndexOf(Site));
                return view;
            });
        }
    }
}
