using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using Slice.Game;

namespace Slice.Ui;

/// <summary>What kind of model an <see cref="IconModel"/> is.</summary>
public enum IconModelKind { Piece, Shape, Block, Bike }

/// <summary>
/// A model that is no item, for an icon: a deco piece, an armour shape (in iron plate), or a block type in a style
/// (its <see cref="Catalogue.StyledKey"/>: a door's size), or a hover bike in a look, each from its own mesh.
/// </summary>
public sealed record IconModel(IconModelKind Kind, string Id);

/// <summary>
/// The pictures in the item lists: every item, deco piece, armour shape and styled block has one, a file in data/pictures, drawn from its
/// own model by tools\item-pictures.ps1 (<c>PictureStudio</c>) and loaded whole before play, so a list opens with them there. Nothing is
/// drawn in play: one the files lack is named, with the command that draws it, and its slot keeps its text.
/// </summary>
public sealed class ItemIcons
{
    /// <summary>A picture's side, pixels.</summary>
    public const int Size = 96;

    static Task<ItemIcons> _loading;

    /// <summary>The one set, loaded once for the whole run: asked for before it is in, it is waited for.</summary>
    public static ItemIcons Shared => Load().GetAwaiter().GetResult();

    /// <summary>Starts the set loading, on a worker.</summary>
    public static Task<ItemIcons> Load() => _loading ??= Task.Run(() => new ItemIcons(Files()));

    public static string Folder => GameData.Own("data/pictures");

    /// <summary>Every picture there is a file of.</summary>
    public static IEnumerable<((string Folder, string Id) Key, string Path)> Files() =>
        from dir in Directory.EnumerateDirectories(Folder)
        from file in Directory.EnumerateFiles(dir, "*.png", SearchOption.AllDirectories)
        select ((Path.GetFileName(dir), Path.ChangeExtension(Path.GetRelativePath(dir, file), null).Replace('\\', '/')), file);

    readonly Dictionary<(string Folder, string Id), Texture2D> _pictures = new();
    readonly HashSet<(string, string)> _missed = new();

    ItemIcons(IEnumerable<((string, string) Key, string Path)> files)
    {
        foreach (var (key, path) in files)
        {
            using var image = new Image();
            Error read = image.LoadPngFromBuffer(File.ReadAllBytes(path));
            if (read != Error.Ok) throw new InvalidDataException($"{path} is no picture ({read})");
            _pictures[key] = ImageTexture.CreateFromImage(image);
        }
    }

    /// <summary>Where an item's picture is: a device shows the device itself, the picture its tile has too; anything else has its own.</summary>
    public static (string Folder, string Id) FileOf(ItemDef item) =>
        item.IsBlock && GameData.Shared.Catalogue.TryGetType(item.BlockId, out BlockType type) && !type.IsArmor ? ("blocks", type.Id) : ("items", item.Id);

    /// <summary>Where a model's picture is: a hover bike in its default look shows the item's own.</summary>
    public static (string Folder, string Id) FileOf(IconModel model) => model.Kind switch
    {
        IconModelKind.Piece => ("pieces", model.Id),
        IconModelKind.Shape => ("shapes", model.Id),
        IconModelKind.Bike => model.Id == Slice.Vehicles.BikeModel.Styles[0].Id ? ("items", "hover-bike") : ("bikes", model.Id),
        _ => ("blocks", model.Id),
    };

    /// <summary>The pictures asked for that there are none of (tests).</summary>
    public int Missed => _missed.Count;

    public Texture2D Get(ItemDef item) => item == null ? null : Of(FileOf(item));

    public Texture2D Get(string itemId) => itemId != null && GameData.Shared.Items.TryGet(itemId, out ItemDef item) ? Get(item) : null;

    /// <summary>The picture of a model that is no item.</summary>
    public Texture2D GetModel(IconModel model) => model == null ? null : Of(FileOf(model));

    Texture2D Of((string Folder, string Id) key)
    {
        if (_pictures.TryGetValue(key, out Texture2D picture)) return picture;
        if (_missed.Add(key)) GD.PushError($"no picture of {key.Folder}/{key.Id}: run tools\\item-pictures.ps1");
        return null;
    }
}
