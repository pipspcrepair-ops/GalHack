using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Godot;

namespace Slice.Boot;

/// <summary>
/// The engine pieces the slice compiles in from other prototypes load their shaders and fonts
/// from their own project's res:// paths (res://shaders/sky.gdshader, res://fonts/...). Rather
/// than copy those files, this packs them, straight from where they live, into a resource pack
/// and mounts it at res:// before anything loads. Their code then runs here unchanged.
///
/// No two folders may put a file at the same path: packing refuses it, naming both files.
/// </summary>
public static class ResourceMount
{
    /// <summary>(prototype folder, folder inside it): mounted at res://(folder inside it).</summary>
    static readonly (string Prototype, string Folder)[] Mounts =
    {
        ("planet-surface", "shaders"),
        ("diegetic-ui", "shaders"),
        ("diegetic-ui", "fonts"),
        ("../shared/Bestiary", "shaders"),
    };

    static bool _mounted;

    public static string PrototypesRoot => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), ".."));

    /// <summary>Packs and mounts everything, once per run. Call before anything loads a shader.</summary>
    public static void Mount()
    {
        if (_mounted) return;
        _mounted = true;
        string pack = Path.Combine(ProjectSettings.GlobalizePath("user://"), "mounted.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(pack));
        // A fresh pack each run, so an edited shader in another prototype shows up here at once.
        string temp = pack + "." + System.Environment.ProcessId + ".tmp";
        using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create)) Pack(zip, Mounts);
        // Several test runs may start at once: each mounts its own copy. Copies left by earlier
        // runs are cleared (one still open by a running game refuses, and stays), but never a
        // fresh one: a run just starting has made it and not opened it yet.
        foreach (string old in Directory.EnumerateFiles(Path.GetDirectoryName(pack), "mounted-*.zip"))
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(old) > TimeSpan.FromHours(1)) TryDelete(old);
        string mine = Path.Combine(Path.GetDirectoryName(pack), $"mounted-{System.Environment.ProcessId}.zip");
        File.Move(temp, mine, overwrite: true);
        if (!ProjectSettings.LoadResourcePack(mine, replaceFiles: false))
            throw new InvalidOperationException($"could not mount {mine}");
        Slice.Surface.SkyLit.Declare();
    }

    /// <summary>
    /// Writes each folder's files into the pack at (folder inside it)/..., the prototype folder taken
    /// from <see cref="PrototypesRoot"/> (an absolute path stands for itself). A second file for a
    /// path already packed throws, naming both: the pack would serve one and silently drop the other.
    /// </summary>
    public static void Pack(ZipArchive zip, IEnumerable<(string Prototype, string Folder)> mounts)
    {
        var packed = new Dictionary<string, string>();
        foreach (var (prototype, folder) in mounts)
        {
            string root = Path.Combine(PrototypesRoot, prototype, folder);
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"cannot mount {root}");
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(Path.Combine(PrototypesRoot, prototype), file).Replace('\\', '/');
                if (relative.EndsWith(".import", StringComparison.Ordinal) || relative.EndsWith(".uid", StringComparison.Ordinal)) continue;
                if (!packed.TryAdd(relative, file)) throw new InvalidOperationException($"cannot mount res://{relative} twice: {packed[relative]} and {file}");
                if (relative.EndsWith(".gdshader", StringComparison.Ordinal))
                {
                    using var entry = new StreamWriter(zip.CreateEntry(relative, CompressionLevel.NoCompression).Open());
                    entry.Write(Slice.Surface.SkyLit.Inject(File.ReadAllText(file))); // every lit shader answers to the sky field
                }
                else zip.CreateEntryFromFile(file, relative, CompressionLevel.NoCompression);
            }
        }
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
