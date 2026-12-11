using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Stars;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Planets.Gen;

namespace Slice.Orbit;

/// <summary>
/// What any star of the catalogue holds, worked out on demand and kept: its system (<see cref="Of"/>) and a short
/// summary of it. Only the orbits are built: no world's terrain is ever generated for a summary.
/// </summary>
public sealed class StarProfile
{
    readonly Galaxy _galaxy;
    readonly StartPlace _start;
    readonly Dictionary<int, StarSystem> _systems = new();
    readonly Dictionary<int, string[]> _lines = new();

    /// <summary>A galaxy whose stars carry nothing: every system as its star makes it (a tool's, a test's).</summary>
    public StarProfile(Galaxy galaxy) => _galaxy = galaxy;

    /// <summary>The galaxy of a game's start: its star carries the start's set, and its system is the one the start made.</summary>
    public StarProfile(StartPlace start) : this(start.Galaxy)
    {
        _start = start;
        _systems[start.Star] = start.System;
    }

    /// <summary>What a star's system carries: the start's set at the start's star, nothing anywhere else (the game's record, as a save would hold it).</summary>
    public Requirements Carried(int id) => id == _start?.Star ? _start.Set : Requirements.None;

    /// <summary>What a star's system gives a body of it made as a world: the start's share at the start's star (<see cref="StartPlace.Share"/>), nothing carried anywhere else.</summary>
    public SystemShare Share(int id, Orbiter body) => id == _start?.Star ? _start.Share(body) : new SystemShare(_galaxy, id, System(id), body, Requirements.None, null);

    /// <summary>
    /// The system of a star: its kind and catalogue seed, carrying what it carries (<see cref="StarSystem.Of"/>), made once and kept.
    /// The one way every star gets its system: the start, the map's summaries, a fold's destination and the sky from there all read it.
    /// </summary>
    public StarSystem System(int id)
    {
        lock (_systems)
        {
            if (_systems.TryGetValue(id, out StarSystem known)) return known;
            return _systems[id] = StarSystem.Of(_galaxy, id, Carried(id));
        }
    }

    /// <summary>Words for a body's temperature.</summary>
    static string Warmth(double kelvin) => kelvin switch { < 120 => "frozen", < 220 => "cold", < 320 => "temperate", < 500 => "hot", _ => "scorched" };

    /// <summary>What is in the system, a line each: its worlds, moons and belts and their types, nearest the star first.</summary>
    public string[] Lines(int id)
    {
        if (_lines.TryGetValue(id, out string[] known)) return known;
        StarSystem s = System(id);
        var lines = new List<string>();
        if (s == null) lines.Add("NO SURVEY");
        else
        {
            int moons = s.Bodies.Count(b => b.Kind == OrbiterKind.Moon), belts = s.Bodies.Count(b => b.Kind == OrbiterKind.Belt);
            int giants = s.Bodies.Count(b => b.Kind == OrbiterKind.GasGiant), rocky = s.Bodies.Count(b => b.Kind == OrbiterKind.Planet);
            lines.Add($"{rocky} rocky, {giants} giant{(giants == 1 ? "" : "s")}, {moons} moon{(moons == 1 ? "" : "s")}, {belts} belt{(belts == 1 ? "" : "s")}");
            foreach (Orbiter b in s.Bodies.Where(b => b.Parent == s.Star && b.Kind != OrbiterKind.Star).OrderBy(b => b.Orbit).Take(8))
            {
                int own = s.Bodies.Count(m => m.Parent == b);
                string kind = b.Kind switch { OrbiterKind.GasGiant => "gas giant", OrbiterKind.Belt => "asteroid belt", _ => $"{Warmth(b.Temperature)} world" };
                lines.Add($"{b.Orbit / StarSystem.AuMetres:0.0} AU  {kind}{(own > 0 ? $", {own} moon{(own == 1 ? "" : "s")}" : "")}");
            }
        }
        return _lines[id] = lines.ToArray();
    }
}
