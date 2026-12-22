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
    static string _pack;

    /// <summary>This run's mounted pack, once mounted.</summary>
    public static string PackPath => _pack;

    /// <summary>Where the packed files come from, for a font that failed to read: the pack, whether it is still there, its size.</summary>
    public static string Describe() =>
        _pack == null ? "The resource pack was never mounted in this run."
        : File.Exists(_pack) ? $"Pack {_pack} is there ({new FileInfo(_pack).Length} bytes, written {File.GetLastWriteTimeUtc(_pack):u})."
        : $"Pack {_pack} is GONE from disk.";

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
        // Several runs may start at once: each mounts its own copy. Copies left by runs that have ended are cleared, never one of a
        // running game's: Godot opens the pack again for every file it reads from it (none is held open), so a pack cleared under a
        // running game fails every shader and font it reads afterwards.
        ClearEnded(Path.GetDirectoryName(pack));
        string mine = Path.Combine(Path.GetDirectoryName(pack), $"mounted-{System.Environment.ProcessId}.zip");
        File.Move(temp, mine, overwrite: true);
        if (!ProjectSettings.LoadResourcePack(mine, replaceFiles: false))
            throw new InvalidOperationException($"could not mount {mine}");
        _pack = mine;
        DiegeticUi.Theme.UiTheme.FontSource = Describe;
        // Every face read now, from the pack just mounted: one that can't be read stops the run here, at its start, naming its path.
        DiegeticUi.Theme.UiTheme.Preload();
        Slice.Surface.SkyLit.Declare();
        Slice.Surface.SurfaceWeather.DeclareGlobals();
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

    /// <summary>
    /// Deletes the packs of runs that have ended (<c>mounted-PID.zip</c> whose process is gone), and no other: a run's pack stays as
    /// long as it runs, however long that is.
    /// </summary>
    public static void ClearEnded(string folder)
    {
        foreach (string old in Directory.EnumerateFiles(folder, "mounted-*.zip"))
        {
            string name = Path.GetFileNameWithoutExtension(old);
            if (int.TryParse(name["mounted-".Length..], out int pid) && Running(pid)) continue;
            TryDelete(old);
        }
    }

    static bool Running(int pid)
    {
        try { using var process = System.Diagnostics.Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        // Something runs under that number, and Windows won't say what: an ended run's number given to one of its own processes, most
        // likely. Its pack is left for a later start to clear; thrown, it stopped the game before its world was begun.
        catch (System.ComponentModel.Win32Exception) { return true; }
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
