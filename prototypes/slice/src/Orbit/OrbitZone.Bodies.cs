using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Surface;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// The bodies with ground in the orbit zone: its own body (<see cref="Home"/>, the frame, holding still) and the moons near
/// enough to be in its world (<see cref="Slice.Worlds.WorldManager.Stays"/>), each where the system has it this moment, from
/// the one model on the one clock (nothing is placed by a crossing). What is within a moon's reach is carried along with it,
/// so a ship waiting by the moon stays by the moon.
/// </summary>
public partial class OrbitZone
{
    /// <summary>The radius of a body's globe from its map's width, m: true scale, as the orbit world's.</summary>
    public static float GlobeRadiusOf(double width, OrbitRules rules) => (float)(width / (2 * Math.PI) * rules.Globe.RadiusScale);

    /// <summary>A body's sizes in the zone, from its map: true scale, as the orbit world's.</summary>
    void Size(Celestial c, double width, double height, float ceiling, float sea)
    {
        c.GlobeRadius = GlobeRadiusOf(width, Rules);
        c.Sea = sea;
        c.AtmosphereRadius = c.GlobeRadius;
        c.Ceiling = ceiling;
        c.ShellRadius = c.RadiusFor(ceiling - Rules.Crossing.Gap);
        c.Map = new GlobeMap(width, height, c.GlobeRadius);
        c.Reach = c.IsOrbitBody ? float.PositiveInfinity : c.RadiusFor(ceiling + Rules.Crossing.Band) + Rules.Space.ReachPast;
    }

    /// <summary>
    /// Adds a moon you can fly to (the first is the nearest), its surface made or to be made
    /// (<paramref name="surface"/>, parked): its globe is painted from that surface's own map once it
    /// is there, and set up a piece a frame.
    /// </summary>
    public Celestial AddMoon(Orbiter body, SurfaceZone surface, float ceiling)
    {
        var c = new Celestial(body, home: false) { Surface = surface, Seen = Home.Seen.SeenFrom(body) };
        Size(c, body.Spec.WidthMeters, body.Spec.HeightMeters, ceiling, body.Spec.Sea.Level);
        if (!body.Spec.Airless) c.AtmosphereRadius = c.GlobeRadius * (1f + (float)Rules.Globe.Atmosphere);
        Moon ??= c;
        Bodies.Add(c);
        if (IsInsideTree()) Hang(c);
        Move();
        return c;
    }

    /// <summary>Its nodes: its solid sphere in the zone, its globe in the view (<see cref="View"/>).</summary>
    void Hang(Celestial c)
    {
        if (c.Sphere != null) return;
        c.Sphere = new Node3D { Name = c.Name.Replace(" ", "") + "Sphere" };
        AddChild(c.Sphere);
        Shell(c);
        c.Globe = new Globe { Name = c.Name.Replace(" ", "") + "Globe", Work = Generation };
        _apart.AddChild(c.Globe);
        Placed(c);
    }

    /// <summary>
    /// The body is solid from the first moment, wherever you meet it: a sphere at its true radius, its
    /// sea level, moving with it. Nothing flies through a body whose ground hasn't streamed in (and the
    /// crossing onto it, high over this, is the way down). A body whose ground stays out of the zone (the star round its
    /// high orbit) has none: nothing in the zone reaches it.
    /// </summary>
    void Shell(Celestial c)
    {
        if (c.Body.Radius > 0.0 && c.Shift.Length() - c.GlobeRadius < Rules.Space.ZoneRadius) c.Sphere.AddChild(Shell(c.GlobeRadius)); // a belt's frame is a point in it, not a body
    }

    static StaticBody3D Shell(float radius)
    {
        var shell = new StaticBody3D { Name = "Shell", CollisionLayer = Layers.World, CollisionMask = 0 };
        shell.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = radius } });
        return shell;
    }

    /// <summary>
    /// The bodies with no ground here whose orbits bring them within the zone (the giant a moon circles, a far moon of its own
    /// orbit world just past what stays in this one): solid at their true radius all the same, never flown into. Only this zone's
    /// own bodies have ground here.
    /// </summary>
    readonly List<(Orbiter Body, Node3D Shell)> _solids = new();
    public IReadOnlyList<(Orbiter Body, Node3D Shell)> OtherSolids => _solids;

    void Solids()
    {
        StarSystem model = Home.Seen;
        Orbiter home = model.Home, host = model.Neighbour;
        foreach (Orbiter b in model.Bodies)
        {
            double closest = b.Parent == home ? b.Orbit : host == null ? double.MaxValue : b == host ? home.Orbit : b.Parent == host ? Math.Abs(b.Orbit - home.Orbit) : double.MaxValue;
            if (closest - b.Radius - Home.Shift.Length() > Rules.Space.ZoneRadius || b == home || b.Radius <= 0.0 || Bodies.Exists(c => c.Body == b)) continue;
            StaticBody3D shell = Shell((float)b.Radius);
            AddChild(shell);
            _solids.Add((b, shell));
        }
    }

    /// <summary>One piece of a moon's globe a frame: painted off the main thread from its own map, then uploaded (one moon at a time).</summary>
    void MoonStep()
    {
        foreach (Celestial c in Moons)
        {
            if (c.Ready) continue;
            if (c.Painting == null)
            {
                if (c.Surface?.Made is not PlanetWorld w) continue;
                c.World = w;
                var rules = Rules.Globe;
                bool clear = w.Sky.Density < SurfaceWeather.NoAir;
                c.Painting = Generation.Run(_ => GlobePaint.Make(w.Spec, w.Map, rules, clear ? (_, _) => 0f : null, (x, z) => w.Palette.FarGround(x, z, 64f)),
                    PlanetSurface.Skies.BodySurfaces.Painters); // in play: a share of the cores
                continue;
            }
            if (!c.Painting.IsCompleted || c.Painting.IsCanceled) continue; // (cancelled: the world is going)
            if (c.Painting.IsFaulted) throw new InvalidOperationException($"{c.Name}'s globe failed to paint", c.Painting.Exception);
            c.SettingUp ??= c.Globe.Setup(c.Painting.Result, c.Body.Ring, c.GlobeRadius, c.AtmosphereRadius, Rules.Globe, new Vector2((float)c.Map.Width, (float)c.Map.Height)).GetEnumerator();
            if (!c.SettingUp.MoveNext())
            {
                c.Ready = true;
                c.SettingUp = null;
            }
            return;
        }
    }

    /// <summary>The body whose reach a point is in: a moon near it, otherwise the orbit world's own body.</summary>
    public Celestial OwnerOf(Vector3 world)
    {
        foreach (Celestial c in Bodies)
            if (!c.IsOrbitBody && world.DistanceTo(c.Centre) < c.Reach) return c;
        return Home;
    }

    /// <summary>
    /// The body a thing goes along with, by where each stood when it was last moved: an orbit stands parked while its people are away, and a moon
    /// that has gone farther than its reach since would leave behind all that hung by it.
    /// </summary>
    Celestial Carrier(N.Vector3 at)
    {
        foreach (Celestial c in Bodies)
            if (!c.IsOrbitBody && N.Vector3.Distance(at, c.ShiftWas) < c.Reach) return c;
        return Home;
    }

    /// <summary>
    /// Every body where the system has it this moment, round the zone's own (which holds still); what is within a moon's
    /// reach goes with it, its node following smoothly.
    /// </summary>
    public void Move()
    {
        if (Bodies.Count < 2 && _solids.Count == 0) return;
        double days = Days;
        StarSystem model = Home.Seen;
        Celestial a = Home;
        StarSystem.Orientation oa = a.Orient(days);
        D3 pa = model.Position(a.Body, days);
        foreach (Celestial c in Bodies) Place(c);
        void Place(Celestial c)
        {
            if (c == a) return;
            StarSystem.Orientation oc = c.Orient(days);
            N.Vector3 pos = G(oa.ToGlobe(model.Position(c.Body, days) - pa));
            N.Quaternion q = FromAxes(G(oa.ToGlobe(oc.X)), G(oa.ToGlobe(oc.Y)), G(oa.ToGlobe(oc.Z)));
            c.TurnWas = c.Turn;
            c.ShiftWas = c.Shift;
            c.Turn = N.Quaternion.Normalize(a.Turn * q);
            c.Shift = a.Shift + N.Vector3.Transform(pos, a.Turn);
            if (!c.Moved)
            {
                c.TurnWas = c.Turn;
                c.ShiftWas = c.Shift;
                c.Moved = true;
            }
            Placed(c);
        }
        foreach (var (b, shell) in _solids) shell.Position = (a.Shift + N.Vector3.Transform(G(oa.ToGlobe(model.Position(b, days) - pa)), a.Turn)).ToGodot();
        if (!IsNodeReady()) return; // not set up yet: no bodies to move
        foreach (Body b in Physics.Bodies)
        {
            if (b.Frame != null) continue; // riders go with what they ride
            Celestial owner = Carrier(b.InParentPosition), was = _held.TryGetValue(b, out Held h) ? h.By : a;
            if (owner != was && VesselOf(b) is { } passed) passed.HandedOn(was, owner);
            if (owner == a) continue;
            N.Quaternion back = N.Quaternion.Conjugate(owner.TurnWas);
            bool held = was == owner;
            N.Vector3 place = held ? h.Place + N.Vector3.Transform(b.InParentPosition - h.At, back) : N.Vector3.Transform(b.InParentPosition - owner.ShiftWas, back);
            N.Quaternion facing = held && b.InParentRotation == h.Turn ? h.Facing : N.Quaternion.Normalize(back * b.InParentRotation);
            if (owner.Turn == owner.TurnWas && owner.Shift == owner.ShiftWas)
            {
                _holding[b] = new Held(owner, place, facing, b.InParentPosition, b.InParentRotation);
                continue;
            }
            N.Quaternion d = N.Quaternion.Normalize(owner.Turn * back);
            b.InParentPosition = owner.Shift + N.Vector3.Transform(place, owner.Turn);
            b.InParentRotation = N.Quaternion.Normalize(owner.Turn * facing);
            _holding[b] = new Held(owner, place, facing, b.InParentPosition, b.InParentRotation);
            b.InParentVelocity = N.Vector3.Transform(b.InParentVelocity, d);
            b.InParentUp = N.Vector3.Transform(b.InParentUp, d);
            Host.BindingOf(b)?.Follow(); // carried, not put down: its node goes on smoothly from where it was drawn
        }
        (_held, _holding) = (_holding, _held);
        _holding.Clear();
    }

    /// <summary>
    /// What a moon carries, in the moon's own frame: its place and facing there, and where and how that last put it in the zone. Tens of kilometres out a place in the
    /// zone is good to a few millimetres: worked on from there at every tick, a ship left still crept metres off in minutes. Its place by the moon
    /// changes only by what it moves itself.
    /// </summary>
    readonly record struct Held(Celestial By, N.Vector3 Place, N.Quaternion Facing, N.Vector3 At, N.Quaternion Turn);

    /// <summary>The body a thing goes along with, and where and how it lies in that one's own frame: by its own sum while a moon carries it (<see cref="Held"/>), so it is the same to the bit till something moves it.</summary>
    internal (Celestial By, N.Vector3 At, N.Quaternion Turn) Lies(Body b)
    {
        if (!_held.TryGetValue(b, out Held h))
        {
            Celestial owner = OwnerOf(b.InParentPosition.ToGodot());
            return (owner, owner.ToGlobe(b.InParentPosition), N.Quaternion.Normalize(N.Quaternion.Conjugate(owner.Turn) * b.InParentRotation));
        }
        N.Quaternion back = N.Quaternion.Conjugate(h.By.Turn);
        return (h.By, h.Place + N.Vector3.Transform(b.InParentPosition - h.At, back), b.InParentRotation == h.Turn ? h.Facing : N.Quaternion.Normalize(back * b.InParentRotation));
    }

    /// <summary>Everything the moons carry, by body, and the next tick's, filled as this one's is read: what is gone or out of their reach is in neither.</summary>
    Dictionary<Body, Held> _held = new(), _holding = new();

    static N.Vector3 G(D3 d) => new((float)d.X, (float)d.Y, (float)d.Z);

    /// <summary>The rotation taking the zone's axes to these (the images of X, Y and Z).</summary>
    internal static N.Quaternion FromAxes(N.Vector3 x, N.Vector3 y, N.Vector3 z)
    {
        var m = new N.Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
        return N.Quaternion.Normalize(N.Quaternion.CreateFromRotationMatrix(m));
    }
}
