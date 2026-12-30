using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Orrery;
using Godot;
using PlanetSurface.Skies;

namespace Slice.Orbit;

/// <summary>
/// The star system you are in, on a holo-table: read from the one celestial source the sky and the warp read (the system and its
/// day), never a second orbit model. Each body sits at its true bearing round the star; its distance is drawn on a square-root
/// scale so the inner worlds don't crowd the star. Moons ring their world close in, at their true bearing round it. Over each
/// world its distance from you, in AU: values, never names. A moon wears none: it reads as its world does. Picking a body sets the jump target, the map's one target.
/// </summary>
public sealed class SystemOrrery : IOrrery
{
    readonly Slice.Game.Game _game;
    StarSystem _model;
    List<OrreryBody> _bodies = new();
    readonly Dictionary<Orbiter, OrreryBody> _of = new();
    double _outer = 1;

    /// <param name="only">The one system it charts, or null for the one you are in.</param>
    public SystemOrrery(Slice.Game.Game game, StarSystem only = null) => (_game, _only) = (game, only);

    readonly StarSystem _only;
    StarSystem Model => _only ?? _game.Worlds.SystemOf(_game.Drawn)?.System;
    double Days => _game.DaysIn(_model);

    public IReadOnlyList<OrreryBody> Bodies
    {
        get
        {
            if (Model != _model) Build();
            return _bodies;
        }
    }

    void Build()
    {
        _model = Model;
        _bodies = new List<OrreryBody>();
        _of.Clear();
        if (_model == null) return;
        var round = _model.Bodies.Where(b => b.Parent == _model.Star).ToList();
        _outer = round.Count == 0 ? 1 : round.Max(b => b.Orbit + b.BeltWidth / 2);
        // Parents before their moons; each moon a step further out than its elder sibling.
        foreach (Orbiter o in _model.Bodies.OrderBy(Depth))
        {
            OrreryKind kind = o.Kind switch
            {
                OrbiterKind.Star => OrreryKind.Star,
                OrbiterKind.GasGiant => OrreryKind.GasGiant,
                OrbiterKind.Moon => OrreryKind.Moon,
                OrbiterKind.Belt => OrreryKind.Belt,
                _ => OrreryKind.World,
            };
            float radius = kind switch { OrreryKind.Star => 0.09f, OrreryKind.GasGiant => 0.055f, OrreryKind.Moon => 0.018f, _ => 0.034f };
            OrreryBody parent = o.Parent != null && o.Parent != _model.Star && _of.TryGetValue(o.Parent, out OrreryBody p) ? p : null;
            float orbit = o.Parent == null ? 0
                : parent == null ? Radial(o.Orbit)
                : parent.Radius + 0.03f + 0.02f * _bodies.Count(b => b.Parent == parent);
            var body = new OrreryBody(o, kind, Colours[kind], radius, orbit, true, parent);
            _of[o] = body;
            _bodies.Add(body);
        }
    }

    static int Depth(Orbiter o)
    {
        int d = 0;
        for (Orbiter p = o.Parent; p != null; p = p.Parent) d++;
        return d;
    }

    static readonly Dictionary<OrreryKind, Color> Colours = new()
    {
        [OrreryKind.Star] = new Color("ffd27a"), [OrreryKind.World] = new Color("2ec4b6"), [OrreryKind.GasGiant] = new Color("d9a25f"),
        [OrreryKind.Moon] = new Color("b8c4d0"), [OrreryKind.Belt] = new Color("8b8f99"),
    };

    /// <summary>A distance from the star, m, on the table: the system's outer edge at the projection's reach.</summary>
    float Radial(double metres) => HoloTable.Reach * (float)Math.Sqrt(Math.Max(0, metres) / _outer);

    /// <summary>A point of the system's frame on the table round the star: its bearing kept, its distance on the table's scale.</summary>
    Vector3 OnTable(D3 p)
    {
        double flat = Math.Sqrt(p.X * p.X + p.Z * p.Z);
        if (flat < 1e-6) return Vector3.Zero;
        float r = Radial(flat);
        return new Vector3((float)(p.X / flat) * r, 0, (float)(p.Z / flat) * r);
    }

    public Vector3 Where(OrreryBody body)
    {
        var o = (Orbiter)body.Key;
        if (_model == null || o.Parent == null || body.Kind == OrreryKind.Belt) return Vector3.Zero;
        D3 at = _model.Position(o, Days);
        if (body.Parent == null) return OnTable(at);
        D3 from = at - _model.Position((Orbiter)body.Parent.Key, Days);
        double flat = Math.Sqrt(from.X * from.X + from.Z * from.Z);
        Vector3 round = flat < 1e-6 ? Vector3.Right : new Vector3((float)(from.X / flat), 0, (float)(from.Z / flat));
        return Where(body.Parent) + round * body.Orbit;
    }

    public (Vector3 At, float Yaw)? You => _model == null ? null : (OnTable(_game.Spaceflight.HereInSystem()), 0f);

    public OrreryBody Selected => _game.Spaceflight.Target?.Body is { } b && _of.TryGetValue(b, out OrreryBody o) ? o : null;

    /// <summary>The jump target, as the map sets it: one target, replacing any other.</summary>
    public void Select(OrreryBody body) => _game.Spaceflight.Target = JumpTarget.To((Orbiter)body.Key);

    public string Label(OrreryBody body)
    {
        if (body == null || body.Parent != null || body.Kind is OrreryKind.Star or OrreryKind.Belt || _model == null) return null;
        double au = (_model.Position((Orbiter)body.Key, Days) - _game.Spaceflight.HereInSystem()).Length / StarSystem.AuMetres;
        return $"{au:0.0} AU";
    }
}
