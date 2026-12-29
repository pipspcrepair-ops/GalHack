using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GalHack.Arms;
using GalHack.Items;
using Godot;
using Slice.Items;
using Slice.Player;

namespace Slice.Arms;

/// <summary>
/// A gun's model in the engine: its drawing (<see cref="GunDrawings"/>) as one mesh, near for the hand it is held in and
/// lighter for everyone else's; a row without a drawing has each part of its generated look (shared/Arms GunLook) as a box,
/// cylinder, sphere, torus or capsule with the held-item finish (HeldFinish: mottled wear, grime
/// in the creases, worn edges) or a glowing emitter lens. No assets. Its muzzle is the look's either way. The same node is held in
/// first person and rendered once for the inventory icon: every weapon item is registered with
/// <see cref="ItemModels"/> as <see cref="Held"/>, so the hands and the icons build the same thing.
/// </summary>
public static class GunModel
{
    /// <summary>Where a gun sits in the glove: its grip's top in the hand, a little smaller than modelled so the view stays open.</summary>
    static readonly Vector3 GripAt = new(0.19f, -0.175f, -0.36f);
    const float GunScale = 0.62f;
    /// <summary>The same as a place in the hands' rig: a gun, and the hands on it (<see cref="GunHands"/>).</summary>
    public static readonly Transform3D InGlove = new(new Basis(Vector3.Up, Mathf.DegToRad(2.5f)).Scaled(Vector3.One * GunScale), GripAt);

    static Armoury _rows;
    /// <summary>The weapon rows (shared/Arms/data/weapons.json), read once.</summary>
    public static Armoury Rows => _rows ??= Armoury.LoadFile(Slice.Game.GameData.SharedPath("Arms", "data", "weapons.json"));

    static readonly ConditionalWeakTable<Node3D, Built> _byRoot = new();

    /// <summary>A weapon item's held model: the gun set in the glove, its muzzle the shots' start.</summary>
    public static ItemModel Held(ItemDef item)
    {
        WeaponDef def = Rows.OfItem(item?.Id);
        if (def == null) return null;
        Built b = Build(def.Base ?? def);
        var root = new Node3D { Name = "Gun", Transform = InGlove };
        root.AddChild(b.Root);
        _byRoot.AddOrUpdate(root, b);
        return new ItemModel { Root = root, Tip = b.Muzzle, Drawing = b.Id };
    }

    /// <summary>The gun inside a held model's root, or null.</summary>
    public static Built Of(Node3D root) => root != null && _byRoot.TryGetValue(root, out Built b) ? b : null;

    /// <summary>
    /// A weapon's model hung on someone else's hand or mount (a node named "Weapon" under it, placed there): a copy of its
    /// weapon's one hung model (<see cref="Hung"/>), sharing its meshes and materials. A hung gun's glows are its weapon's,
    /// the same on every copy (only the held gun's rings light by stage: <see cref="Held"/>).
    /// </summary>
    public static Built Hang(Node3D on, WeaponDef def, Transform3D at)
    {
        HungLook look = Hung(def);
        var b = new Built { Root = new Node3D { Name = def.Id }, Id = look.Id, Spec = look.Spec };
        foreach (var (name, mesh, material, place, cast) in look.Parts)
            b.Root.AddChild(new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material, Transform = place, CastShadow = cast });
        b.Muzzle = new Node3D { Name = "Muzzle", Position = look.Muzzle };
        b.Root.AddChild(b.Muzzle);
        b.Rings.AddRange(look.Rings);
        b.Glows.AddRange(look.Glows);
        var hold = new Node3D { Name = "Weapon", Transform = at };
        hold.AddChild(b.Root);
        on.AddChild(hold);
        _byRoot.AddOrUpdate(hold, b);
        return b;
    }

    /// <summary>A weapon's hung model as made once: its drawn parts (the worn ones merged into one), where its muzzle is, and its glowing materials.</summary>
    sealed record HungLook(string Id, GunModelSpec Spec, List<(string Name, Mesh Mesh, Material Material, Transform3D At, GeometryInstance3D.ShadowCastingSetting Cast)> Parts,
        Vector3 Muzzle, List<ShaderMaterial> Rings, List<ShaderMaterial> Glows);

    static readonly ConditionalWeakTable<WeaponDef, HungLook> _hung = new(); // (a world's own weapon table is its own rows: by the row, not its id)

    /// <summary>
    /// A weapon's hung model, made once (its parts cut and merged into one draw: a town has dozens of these in hand), its meshes
    /// and materials shared by every hand it is hung on. Making one took 7 to 8 ms, and a building's people came into view
    /// five at a time (T4.10). Only what it is made of is kept, never its nodes.
    /// </summary>
    static HungLook Hung(WeaponDef def)
    {
        if (_hung.TryGetValue(def, out HungLook look)) return look;
        Built one = Build(def, near: false);
        Slice.Player.HeldFinish.Merge(one.Root);
        var parts = new List<(string, Mesh, Material, Transform3D, GeometryInstance3D.ShadowCastingSetting)>();
        foreach (Node n in one.Root.GetChildren())
            if (n is MeshInstance3D mi && !mi.IsQueuedForDeletion()) parts.Add((mi.Name, mi.Mesh, mi.MaterialOverride, mi.Transform, mi.CastShadow));
        look = new HungLook(one.Id, one.Spec, parts, one.Muzzle.Position, one.Rings, one.Glows);
        one.Root.Free();
        _hung.AddOrUpdate(def, look);
        return look;
    }

    /// <summary>A weapon made ready to hang while a world loads, not as its first carrier comes into view; false when it already was.</summary>
    public static bool ReadyToHang(WeaponDef def)
    {
        if (_hung.TryGetValue(def, out _)) return false;
        Hung(def);
        return true;
    }

    /// <summary>A held gun's life in the hand: its charge rings lit by stage. (A reload lowers hand and gun together: Hands.)</summary>
    public static void Animate(Node3D root, Gun gun)
    {
        Built b = Of(root);
        if (b == null) return;
        if (gun != null && gun.Base.Id != b.Id) gun = null;
        if (b.Rings.Count > 0) LightRings(b, gun != null && gun.Charging ? Math.Max(1, gun.Stage) : 0);
    }

    static readonly List<Built> _kicking = new();

    /// <summary>
    /// Someone else's gun goes off in their hands: it jumps straight back along its barrel into
    /// their shoulder or body (further for a heavy gun) with a small rise of the muzzle, never
    /// sideways, then settles over a few frames, so you see the shot leave it. (The player's own gun
    /// kicks in the hands: Hands.Recoil.)
    /// </summary>
    public static void Kick(Built b, WeaponDef d)
    {
        if (b == null || !GodotObject.IsInstanceValid(b.Root) || Clip.IsBow(d)) return; // (a bow stays in its hand: only its string flies)
        b.Kick = 1f;
        b.KickBack = 0.05f + 0.02f * d.Shake;
        b.KickDegrees = 2f + 1.5f * d.Shake;
        if (!_kicking.Contains(b)) _kicking.Add(b);
    }

    /// <summary>
    /// Every frame: kicked guns settle (about a tenth of a second). The kick is laid in the gun's own
    /// frame (barrel along -Z): back along +Z, and the muzzle turned up about the one axis square to
    /// both the barrel and the world's up, however the hand holding it is turned.
    /// </summary>
    public static void Settle(float dt)
    {
        for (int i = _kicking.Count - 1; i >= 0; i--)
        {
            Built b = _kicking[i];
            if (!GodotObject.IsInstanceValid(b.Root) || b.Root.GetParent() is not Node3D hold || !hold.IsInsideTree()) { _kicking.RemoveAt(i); continue; }
            b.Kick = MathF.Max(0f, b.Kick - dt * 9f);
            float k = b.Kick * b.Kick;
            Vector3 up = (hold.GlobalBasis.Inverse() * Vector3.Up).Normalized();
            Vector3 axis = Vector3.Forward.Cross(up);
            Basis rise = axis.LengthSquared() > 1e-4f ? new Basis(axis.Normalized(), Mathf.DegToRad(b.KickDegrees * k)) : Basis.Identity;
            b.Root.Transform = new Transform3D(rise, Vector3.Back * b.KickBack * k);
            if (b.Kick <= 0f) _kicking.RemoveAt(i);
        }
    }

    /// <summary>The built model: its root, the muzzle node (flashes and shots start there), and its emitters by role.</summary>
    public sealed class Built
    {
        public Node3D Root;
        public Node3D Muzzle;
        /// <summary>The weapon row's id.</summary>
        public string Id;
        /// <summary>How much of a shot's kick is left (1 just fired, 0 settled), and the full kick: metres back, degrees of muzzle rise.</summary>
        public float Kick, KickBack, KickDegrees;
        public GunModelSpec Spec;
        /// <summary>Charge rings, one per stage, lit as it charges.</summary>
        public readonly List<ShaderMaterial> Rings = new();
        /// <summary>Every glowing part (dimmed while reloading, pulsing on a living gun).</summary>
        public readonly List<ShaderMaterial> Glows = new();
    }

    static readonly StringName Glow = "glow";

    /// <summary>
    /// A weapon's model: a drawn gun's as the hand before the eye holds it (<paramref name="near"/>) or as others carry it; any other's
    /// worn parts cut where one lies on another (<see cref="Slice.Game.Assembled.Cut"/>): no two faces fight.
    /// </summary>
    public static Built Build(WeaponDef def, bool near = true)
    {
        if ((def.Base ?? def).Id is var id && GunDrawings.Has(id)) return Drawn(def, GunDrawings.Draw(id, near));
        Built b = def.Delivery == Delivery.Strike ? Hand(def) : Gun(def);
        Slice.Game.Assembled.Cut(b.Root, HeldFinish.Worn);
        return b;
    }

    /// <summary>A drawn gun: all of it one mesh, and one more for each stage of its charge in the hand it is held in (they light one by one: <see cref="LightRings"/>).</summary>
    static Built Drawn(WeaponDef def, GunMesher drawn)
    {
        var b = new Built { Root = new Node3D { Name = def.Id }, Spec = GunLook.Build(def), Id = def.Id };
        void Add(string name, Mesh mesh, Material material) =>
            b.Root.AddChild(new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var (body, stages) = drawn.Done();
        Add("Parts", body, drawn.Near ? GunFinish.Held : GunFinish.Hung);
        for (int i = 0; i < stages.Length; i++)
        {
            ShaderMaterial lit = GunFinish.Stage();
            b.Rings.Add(lit);
            Add($"Stage{i}", stages[i], lit);
        }
        b.Muzzle = new Node3D { Name = "Muzzle", Position = new Vector3(b.Spec.Muzzle.X, b.Spec.Muzzle.Y, b.Spec.Muzzle.Z) };
        b.Root.AddChild(b.Muzzle);
        return b;
    }

    static Built Gun(WeaponDef def)
    {
        GunModelSpec spec = GunLook.Build(def);
        var b = new Built { Root = new Node3D { Name = def.Id }, Spec = spec, Id = def.Id };
        foreach (LookPart p in spec.Parts)
        {
            Mesh mesh = MeshOf(p);
            Color c = ColourOf(p.Colour);
            Material mat;
            if (p.Finish == Finish.Emitter)
            {
                var e = HeldFinish.Emitter(mesh is TorusMesh ? new CylinderMesh { TopRadius = p.Size.Y, Height = 0.004f } : mesh, c);
                if (p.Role == Role.Ring) { b.Rings.Add(e); e.SetShaderParameter(Glow, 0.15f); }
                b.Glows.Add(e);
                mat = e;
            }
            else mat = HeldFinish.Make(mesh, c, p.Wear, p.Rough, p.Metal, p.Index * 1.37f + (int)p.Role * 3.1f);
            var mi = new MeshInstance3D
            {
                Mesh = mesh, MaterialOverride = mat, Position = new Vector3(p.At.X, p.At.Y, p.At.Z),
                RotationDegrees = new Vector3(p.Turn.X, p.Turn.Y, p.Turn.Z), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            b.Root.AddChild(mi);
        }
        b.Muzzle = new Node3D { Name = "Muzzle", Position = new Vector3(spec.Muzzle.X, spec.Muzzle.Y, spec.Muzzle.Z) };
        b.Root.AddChild(b.Muzzle);
        return b;
    }

    /// <summary>
    /// A hand weapon's model, in the gun's frame (the grip at the origin, the business end along -Z,
    /// up +Y): its look's stock names the head (club, blade, spear; a fist has none), its body the
    /// haft. The "muzzle" is the striking end.
    /// </summary>
    static Built Hand(WeaponDef def)
    {
        LookSpec l = def.Look;
        var b = new Built { Root = new Node3D { Name = def.Id }, Id = def.Id };
        Color wood = ColourOf(l.Accent), steel = new(0.55f, 0.56f, 0.58f), dark = new(0.2f, 0.2f, 0.21f);
        float len = MathF.Max(0.05f, l.Body);
        int n = 0;
        void Part(Mesh mesh, Vector3 at, Vector3 turn, Color c, float metal)
        {
            var mi = new MeshInstance3D
            {
                Mesh = mesh, MaterialOverride = HeldFinish.Make(mesh, c, 0.5f, 0.7f, metal, n++ * 1.37f),
                Position = at, RotationDegrees = turn, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            b.Root.AddChild(mi);
        }
        Vector3 tip = Vector3.Zero;
        switch (l.Stock)
        {
            case "club":
                Part(new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.05f, Height = len + 0.14f, RadialSegments = 10, Rings = 1 }, new Vector3(0f, 0f, 0.07f - (len + 0.14f) * 0.5f), new Vector3(-90f, 0f, 0f), wood, 0f);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * MathF.PI * 0.5f + 0.4f;
                    var dir = new Vector3(MathF.Cos(a), MathF.Sin(a), 0f);
                    Part(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.014f, Height = 0.07f, RadialSegments = 5, Rings = 1 }, new Vector3(0f, 0f, -len * (0.7f + i * 0.06f)) + dir * 0.06f, new Vector3(0f, 0f, Mathf.RadToDeg(a) - 90f), dark, 0.6f);
                }
                tip = new Vector3(0f, 0f, -len);
                break;
            case "blade":
                Part(new CylinderMesh { TopRadius = 0.017f, BottomRadius = 0.017f, Height = 0.13f, RadialSegments = 8, Rings = 1 }, new Vector3(0f, 0f, 0.04f), new Vector3(-90f, 0f, 0f), wood, 0f);
                Part(new BoxMesh { Size = new Vector3(0.03f, 0.075f, 0.012f) }, new Vector3(0f, 0.004f, -0.025f), Vector3.Zero, dark, 0.6f); // the guard between grip and blade
                Part(new BoxMesh { Size = new Vector3(0.008f, 0.05f, len * 0.8f) }, new Vector3(0f, 0.004f, -0.025f - len * 0.4f), Vector3.Zero, steel, 0.8f);
                Part(new BoxMesh { Size = new Vector3(0.008f, 0.065f, len * 0.16f) }, new Vector3(0f, 0.008f, -0.025f - len * 0.88f), Vector3.Zero, steel, 0.8f);
                tip = new Vector3(0f, 0f, -0.025f - len);
                break;
            case "spear":
                Part(new CylinderMesh { TopRadius = 0.016f, BottomRadius = 0.017f, Height = len, RadialSegments = 8, Rings = 1 }, new Vector3(0f, 0f, 0.15f - len * 0.5f), new Vector3(-90f, 0f, 0f), wood, 0f);
                Part(new CylinderMesh { TopRadius = 0.034f, BottomRadius = 0.034f, Height = 0.07f, RadialSegments = 8, Rings = 1 }, new Vector3(0f, 0f, 0.15f - len), new Vector3(-90f, 0f, 0f), dark, 0.2f);
                Part(new BoxMesh { Size = new Vector3(0.012f, 0.05f, 0.22f) }, new Vector3(0f, 0f, 0.15f - len - 0.13f), Vector3.Zero, steel, 0.8f);
                Part(new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.02f, Height = 0.04f, RadialSegments = 8, Rings = 1 }, new Vector3(0f, 0f, 0.15f), new Vector3(-90f, 0f, 0f), dark, 0.6f); // the butt's cap
                tip = new Vector3(0f, 0f, 0.15f - len - 0.24f);
                break;
        }
        b.Muzzle = new Node3D { Name = "Muzzle", Position = tip };
        b.Root.AddChild(b.Muzzle);
        return b;
    }

    /// <summary>Lights the charge rings up to a stage (0: all dim).</summary>
    public static void LightRings(Built b, int stage)
    {
        for (int i = 0; i < b.Rings.Count; i++) b.Rings[i].SetShaderParameter(Glow, i < stage ? 1.6f : 0.15f);
    }

    /// <summary>Every glowing part at a level (1 normal).</summary>
    public static void SetGlow(Built b, float level, int skipRings = 1)
    {
        foreach (ShaderMaterial m in b.Glows)
            if (skipRings == 0 || !b.Rings.Contains(m)) m.SetShaderParameter(Glow, level);
    }

    static Mesh MeshOf(LookPart p) => p.Shape switch
    {
        PartShape.Box => new BoxMesh { Size = new Vector3(p.Size.X, p.Size.Y, p.Size.Z) },
        PartShape.Cylinder => new CylinderMesh { TopRadius = p.Size.X, Height = p.Size.Y, BottomRadius = p.Size.Z > 0f ? p.Size.Z : p.Size.X, RadialSegments = 14, Rings = 1 },
        PartShape.Sphere => new SphereMesh { Radius = p.Size.X, Height = p.Size.Y, RadialSegments = 14, Rings = 7 },
        PartShape.Torus => new TorusMesh { InnerRadius = p.Size.X, OuterRadius = p.Size.Y, Rings = 14, RingSegments = 6 },
        _ => new CapsuleMesh { Radius = p.Size.X, Height = Mathf.Max(p.Size.Y, p.Size.X * 2.01f), RadialSegments = 14, Rings = 4 },
    };

    public static Color ColourOf(uint rgb) => new(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f);
}
