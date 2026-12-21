using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace GalHack.View;

/// <summary>
/// The engine-wide render state's one owner, the view of the world being drawn (root-fix task T2.7; ARCHITECTURE.md rule 12). Shader
/// globals are process-wide: a world only offers its values here (<see cref="Global"/>), each kept as its own, and the view writes the
/// engine from the world it draws alone, at once while that world is drawn and in full the moment another is (<see cref="Drawn"/>),
/// so a world simulating undrawn never leaves its values on what the drawn one shows. A name the drawn world hasn't offered stands at
/// its default (its project setting, or the one given here): a world with no weather shows no weather, whichever world went before.
/// </summary>
public static class Render
{
    /// <summary>A world's own values, by the picture it is drawn in, and the world whose nodes offered each (a node lent into another picture offers into it).</summary>
    sealed class Offered
    {
        public readonly Dictionary<StringName, (Variant Value, World3D From)> Values = new();
    }

    static readonly ConditionalWeakTable<World3D, Offered> _offered = new();
    static readonly Dictionary<StringName, Variant> _defaults = new();
    static readonly Dictionary<StringName, Variant> _written = new();
    static readonly HashSet<StringName> _names = new();

    /// <summary>The picture last drawn (<see cref="Drawn"/>), or null until a view says.</summary>
    static World3D _drawn;

    /// <summary>A global added at run time, with its default.</summary>
    public static void Add(StringName name, RenderingServer.GlobalShaderParameterType type, Variant value)
    {
        RenderingServer.GlobalShaderParameterAdd(name, type, value);
        _defaults[name] = value;
        _names.Add(name);
        _written[name] = value;
    }

    /// <summary>What a global stands at where the drawn world offers none, over its project setting.</summary>
    public static void Default(StringName name, Variant value)
    {
        _defaults[name] = value;
        _names.Add(name);
    }

    /// <summary>
    /// A world's value for a global, offered by one of its nodes: kept as that world's (or as the picture's it is lent into), and written
    /// to the engine only if the view draws that picture now.
    /// </summary>
    public static void Global(Node from, StringName name, Variant value)
    {
        if (from == null || !from.IsInsideTree()) return;
        World3D picture = PictureOf(from, out World3D own);
        if (picture == null) return;
        _offered.GetOrCreateValue(picture).Values[name] = (value, own);
        _names.Add(name);
        if (picture == DrawnBy(from)) Write(name, value);
    }

    /// <summary>The view now draws <paramref name="picture"/>: every global is written from it (its own value, else the default).</summary>
    public static void Drawn(World3D picture)
    {
        _drawn = picture;
        foreach (StringName name in Names()) Write(name, Expected(name));
    }

    /// <summary>A node and everything under it given back to its own world's picture: what it offered into <paramref name="into"/> goes, and what the drawn picture shows of it then is its own again.</summary>
    public static void Returned(World3D into, World3D own)
    {
        if (into == null || !_offered.TryGetValue(into, out Offered o)) return;
        var gone = new List<StringName>();
        foreach (var (name, (_, from)) in o.Values)
            if (from == own) gone.Add(name);
        foreach (StringName name in gone)
        {
            o.Values.Remove(name);
            if (into == _drawn) Write(name, Expected(name));
        }
    }

    /// <summary>
    /// Every global the view owns, against the drawn picture's: how many there are, and those last written to the engine otherwise
    /// (tests). The engine's own value can't be read back outside the editor: that nothing else writes one is the source's to show
    /// (every writer goes through here).
    /// </summary>
    public static int Check(List<string> wrong)
    {
        int n = 0;
        foreach (StringName name in Names())
        {
            Variant want = Expected(name);
            if (want.VariantType == Variant.Type.Nil) continue; // (none to hold: never offered, no default)
            n++;
            Variant has = _written.TryGetValue(name, out Variant w) ? w : Project(name);
            if (!Same(want, has)) wrong.Add($"{name} {has} where the drawn world's is {want}");
        }
        return n;
    }

    /// <summary>The picture the view draws now: the one it last said, else (a scene with one world) the window's own.</summary>
    static World3D DrawnBy(Node n) => _drawn ?? n.GetTree()?.Root.FindWorld3D();

    /// <summary>The picture a node is drawn in: the world it is lent into, else its own world's; <paramref name="own"/> its own world's either way.</summary>
    static World3D PictureOf(Node n, out World3D own)
    {
        own = n.GetViewport()?.FindWorld3D();
        for (Node a = n; a != null; a = a.GetParent())
        {
            if (a is Viewport) break;
            if (a.HasMeta(Viewer.LentTo) && a.GetMeta(Viewer.LentTo).AsGodotObject() is World3D lent) return lent;
        }
        return own;
    }

    static Variant Expected(StringName name)
    {
        if (_drawn != null && _offered.TryGetValue(_drawn, out Offered o) && o.Values.TryGetValue(name, out var v)) return v.Value;
        return _defaults.TryGetValue(name, out Variant d) ? d : Project(name);
    }

    /// <summary>A global's value in the project's settings, or nothing.</summary>
    static Variant Project(StringName name)
    {
        Variant set = ProjectSettings.GetSetting(ProjectGlobals + name);
        return set.VariantType == Variant.Type.Dictionary ? set.AsGodotDictionary()["value"] : default;
    }

    /// <summary>Every global: the project's (read once from its settings: the renderer's own list is the editor's alone), and those added, defaulted or offered here.</summary>
    static IEnumerable<StringName> Names()
    {
        if (_project == null)
        {
            _project = new List<StringName>();
            foreach (Godot.Collections.Dictionary p in ProjectSettings.Singleton.GetPropertyList())
                if (p["name"].AsString() is { } key && key.StartsWith(ProjectGlobals)) _project.Add(key[ProjectGlobals.Length..]);
        }
        var all = new HashSet<StringName>(_names);
        all.UnionWith(_project);
        return all;
    }

    const string ProjectGlobals = "shader_globals/";
    static List<StringName> _project;

    /// <summary>Written only when it changes: a texture set anew rebinds every material that reads it (SkyLight: a frame of 25 to 31 ms).</summary>
    static void Write(StringName name, Variant value)
    {
        if (value.VariantType == Variant.Type.Nil) return;
        if (_written.TryGetValue(name, out Variant was) && Same(was, value)) return;
        _written[name] = value;
        RenderingServer.GlobalShaderParameterSet(name, value);
    }

    static bool Same(Variant a, Variant b) => a.VariantType == b.VariantType && Equals(a.Obj, b.Obj) || a.VariantType == Variant.Type.Rid && b.VariantType == Variant.Type.Rid && a.AsRid() == b.AsRid();
}
