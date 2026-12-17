using System.Collections.Generic;
using System.IO;
using Godot;

namespace GalHack.Structures.Presentation;

/// <summary>
/// The sign set's pictures, the game's one copy of each (shared/Signs/data, by name): the HUD's alerts draw them, and the blocks'
/// material holds those the looks name (<see cref="Sign"/>).
/// </summary>
public static class SignSet
{
    static string PathOf(string name) => ProjectSettings.GlobalizePath($"res://../../shared/Signs/data/{name}.png");

    /// <summary>Whether the set has this sign.</summary>
    public static bool Has(string name) => File.Exists(PathOf(name));

    /// <summary>A sign's picture with its mipmaps, or null if the set has none of the name.</summary>
    public static Image Picture(string name)
    {
        if (!Has(name)) return null;
        Image image = Image.LoadFromFile(PathOf(name));
        image.Convert(Image.Format.Rgba8);
        image.FixAlphaEdges(); // its clear corners' colour would darken its edge in the smaller mipmaps
        image.GenerateMipmaps();
        return image;
    }

    /// <summary>These signs' pictures as one texture, a layer each.</summary>
    public static Texture2DArray Layers(IEnumerable<string> names)
    {
        var pictures = new Godot.Collections.Array<Image>();
        foreach (string name in names) pictures.Add(Picture(name) ?? throw new FileNotFoundException($"a look names the sign '{name}', which the set (shared/Signs/data) doesn't have"));
        var layers = new Texture2DArray();
        layers.CreateFromImages(pictures);
        return layers;
    }
}
