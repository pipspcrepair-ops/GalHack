using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Planets.Gen;
using PlanetSurface.Poi;
using PlanetSurface.World;

namespace PlanetSurface;

/// <summary>
/// A world's fingerprint: one hash for each part it is built from (its ground, where it lands, where each place is seated to the
/// metre, the city, its lots and grounds, the rest of the infrastructure). Read off the built world by reflection, so a field added
/// to any part is in the print without a change here. planet-surface's <c>SurfaceTest --only=Dump</c> writes it to compare one
/// seed across a change; the slice's SameWorldTest compares two builds of one seed (root-fix task T1.5).
/// </summary>
public static class WorldPrint
{
    /// <summary>The parts of a world, by name.</summary>
    static (string Name, object Part)[] Parts(PlanetWorld w)
    {
        var infra = w.Infra;
        WorldMap map = w.Map;
        return new (string, object)[]
        {
            ("ground", new object[] { map.Elevation, map.SeaDepth, map.Biome, map.RiverLevel, map.Landform }), ("landing", w.Landing),
            ("pois", w.Pois),
            ("routes", infra.Routes), ("structures", infra.Structures), ("ruins", infra.Ruins), ("places", infra.Places),
            ("lots", infra.Lots), ("planned", infra.PlannedRoutes), ("isolated", infra.Isolated), ("wrecks", infra.Wrecks),
            ("landing spots", infra.LandingSpots), ("grids", infra.Grids), ("city", infra.City), ("power", infra.Power),
            ("blasts", infra.Blasts), ("craters", infra.Craters), ("targets", infra.Targets), ("grounds", infra.Grounds),
            ("counts", new int[] { infra.Unrouted, infra.SeaSeparated, infra.TownStreets, infra.NeighbourLanes, infra.Spurs, infra.RailDropped }),
        };
    }

    /// <summary>One part of a world as printed: its hash (12 hex digits), how many things it holds, and each thing's own hash and name.</summary>
    public sealed record Part(string Name, string Hash, int Count, string[] Items, string[] Names);

    /// <summary>A world printed part by part; nothing of the world is kept.</summary>
    public static Part[] Of(PlanetWorld w) => Parts(w).Select(p => Of(p.Name, p.Part)).ToArray();

    /// <summary>One part, printed.</summary>
    public static Part Of(string name, object part)
    {
        var text = new StringBuilder();
        try { Print(text, part, 0, new HashSet<object>(ReferenceEqualityComparer.Instance)); }
        catch (Exception e) { text.Append("ERR " + e.GetType().Name); }
        List<object> items = part is IEnumerable seq && part is not string ? seq.Cast<object>().ToList() : new List<object>();
        return new Part(name, Hash(text), part is ICollection c ? c.Count : 1, items.Select(Item).ToArray(), items.Select(Name).ToArray());
    }

    /// <summary>Where two prints of a part first part ways: the first thing of a list that differs, as each print has it; null when alike.</summary>
    public static string FirstUnlike(Part a, Part b)
    {
        if (a.Hash == b.Hash) return null;
        for (int i = 0; i < Math.Max(a.Items.Length, b.Items.Length); i++)
            if (i >= a.Items.Length || i >= b.Items.Length || a.Items[i] != b.Items[i])
                return $"item {i} of {a.Items.Length} / {b.Items.Length}: {(i < a.Names.Length ? a.Names[i] : "nothing")}; then {(i < b.Names.Length ? b.Names[i] : "nothing")}";
        return "it differs";
    }

    /// <summary>One thing of a list, printed as the list prints it (a place by its seat: printed whole, its build would be read).</summary>
    static string Item(object o)
    {
        var text = new StringBuilder();
        Print(text, o, 1, new HashSet<object>(ReferenceEqualityComparer.Instance));
        return Hash(text);
    }

    /// <summary>A short name for one thing of a part: a place by its name and seat, anything else as it prints itself.</summary>
    static string Name(object o) => o switch
    {
        null => "nothing",
        PoiSite s => $"{s.Name} at {s.Origin} turned {s.Rotation}{(s.Pending || s.Layout == null ? "" : $", laid out {s.Layout.Occupied.Size}")}{(s.Planned is { } p ? $", planned at {p.X:F2}, {p.Z:F2}" : "")}",
        _ when o.ToString() == o.GetType().FullName => $"{o.GetType().Name} {Clip(string.Join(", ", o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance).Take(8).Select(f => $"{f.Name} {f.GetValue(o)}")))}",
        _ => Clip(o.ToString()),
    };

    static string Clip(string s) => s.Length <= 240 ? s : s[..240] + "...";

    static string Hash(StringBuilder text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..12];

    static readonly HashSet<string> Shallow = new() { "FamilyDef", "RegionPlan", "PoiLibrary", "PoiCatalog", "WorldMap", "PlanetTerrainSource" };

    static void Print(StringBuilder sb, object o, int depth, HashSet<object> path)
    {
        if (o == null) { sb.Append("~;"); return; }
        Type t = o.GetType();
        if (o is float f) { sb.Append(BitConverter.SingleToInt32Bits(f)).Append(';'); return; }
        if (o is double d) { sb.Append(BitConverter.DoubleToInt64Bits(d)).Append(';'); return; }
        if (t.IsPrimitive || o is string || o is decimal || t.IsEnum) { sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture)).Append(';'); return; }
        if (o is Delegate || o is Godot.GodotObject || o is Type) return;
        // A field of numbers (the map's heights) by its bytes, not a number at a time.
        if (o is Array { Rank: 1 } raw && t.GetElementType()!.IsPrimitive) { sb.Append(Convert.ToHexString(SHA256.HashData(Bytes(raw)))).Append(';'); return; }
        if (depth > 9) { sb.Append("..;"); return; }
        if (!t.IsValueType && !path.Add(o)) { sb.Append("^;"); return; }
        try
        {
            if (Shallow.Contains(t.Name)) { sb.Append(t.Name).Append(';'); return; }
            // A site met inside something else is named, not unpicked again.
            if (depth > 0 && o is PoiSite site) { sb.Append("site ").Append(site.Name).Append(' ').Append(site.Origin).Append(' ').Append(site.Rotation).Append(';'); return; }
            if (o is IEnumerable seq)
            {
                sb.Append('[');
                var items = seq.Cast<object>();
                if (o is HashSet<int> || o is HashSet<long>) items = items.OrderBy(x => Convert.ToInt64(x));
                foreach (object item in items) Print(sb, item, depth + 1, path);
                sb.Append(']');
                return;
            }
            sb.Append('{');
            foreach (FieldInfo fld in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (!fld.Name.EndsWith("Ms")) Print(sb, fld.GetValue(o), depth + 1, path);
            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0 || !p.CanRead) continue;
                // Properties that only restate fields (Stamps, Center) are skipped by name; the rest are read.
                if (p.Name.EndsWith("Ms") || p.Name is "Stamps" or "Center" or "Count") continue;
                object v;
                try { v = p.GetValue(o); } catch (Exception) { continue; }
                Print(sb, v, depth + 1, path);
            }
            sb.Append('}');
        }
        finally { if (!t.IsValueType) path.Remove(o); }
    }

    static byte[] Bytes(Array a) => a switch
    {
        float[] x => MemoryMarshal.AsBytes(x.AsSpan()).ToArray(),
        byte[] x => x,
        int[] x => MemoryMarshal.AsBytes(x.AsSpan()).ToArray(),
        _ => Encoding.UTF8.GetBytes(string.Join(",", a.Cast<object>())),
    };
}
