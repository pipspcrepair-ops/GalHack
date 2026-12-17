using GalHack.Structures;
using Godot;

namespace GalHack.Structures.Presentation;

/// <summary>
/// Reads the structure data through Godot's file system, so res:// works in the editor and in
/// exported builds alike. The core itself only ever sees text.
/// </summary>
public static class GameData
{
    public const string DataDir = "res://data";
    public const string ExampleBlueprint = "res://data/blueprints/lancer.gbp";

    static Catalogue _catalogue;

    /// <summary>The game's one catalogue (<see cref="Catalogue.LoadGame"/>): building's data plus the shared parts.</summary>
    public static Catalogue Catalogue => _catalogue ??= Load();

    /// <summary>The catalogue read afresh.</summary>
    internal static Catalogue Load() => Catalogue.LoadGame(path => ReadText(ProjectSettings.GlobalizePath($"res://../../{path}")));

    public static string ReadText(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file == null) throw new System.IO.FileNotFoundException($"cannot read {path}: {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }
}
